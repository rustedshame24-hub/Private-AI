using System.Runtime.CompilerServices;
using System.Text;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

/// <summary>
/// A question that is saved and waiting for the model's answer. Streaming the answer and saving
/// it are one step, so a reply is stored only when it arrived completely.
/// </summary>
public sealed class PendingReply
{
    private readonly Conversation _conversation;
    private readonly AnswerSource? _requestedSource;
    private readonly string? _requestedConnector;
    private readonly ReplyRequests _requests;
    private readonly AnswerSourcePicker _picker;
    private readonly IChatModel _chatModel;
    private readonly IConversationRepository _repository;
    private readonly ChatActivity _chatActivity;
    private readonly TimeProvider _timeProvider;

    internal PendingReply(
        Conversation conversation,
        string model,
        AnswerSource? requestedSource,
        string? requestedConnector,
        ReplyRequests requests,
        AnswerSourcePicker picker,
        IChatModel chatModel,
        IConversationRepository repository,
        ChatActivity chatActivity,
        TimeProvider timeProvider)
    {
        _conversation = conversation;
        Model = model;
        _requestedSource = requestedSource;
        _requestedConnector = requestedConnector;
        _requests = requests;
        _picker = picker;
        _chatModel = chatModel;
        _repository = repository;
        _chatActivity = chatActivity;
        _timeProvider = timeProvider;
        UserMessageId = conversation.Messages[^1].Id;
    }

    public Guid ConversationId => _conversation.Id;

    public string Title => _conversation.Title;

    public Guid UserMessageId { get; }

    public string Model { get; }

    /// <summary>
    /// Streams the answer piece by piece, then saves it and reports <see cref="ReplyFinished"/>. While it
    /// streams, <see cref="ChatActivity"/> counts the chat as busy, so document indexing waits.
    /// </summary>
    /// <remarks>
    /// First the answer source: the one the request named, or the one the model picks in a round that is not shown
    /// (<see cref="AnswerSourcePicker"/>), reported as <see cref="ReplySourceChosen"/>. When documents are ready, they
    /// are searched before the picker, which is told the closest passage; that search is reused if it picks them.
    /// The documents' passages are then sent (<see cref="ReplySourcesFound"/>), or the source's tools offered.
    /// With tools the reply may take two rounds. In the first the model may call them; each call is run and
    /// reported as <see cref="ReplyToolCalled"/>. The second offers no tools: the same question with the
    /// results in the system prompt (see <see cref="IChatToolbox.AnswerInstructions"/>), and the model answers.
    /// Both get the question alone, without the history: a follow-up such as "bikin pie" is first rewritten into
    /// a question that stands on its own (<see cref="FollowUpQuestion"/>), in a round that is not shown.
    /// </remarks>
    /// <exception cref="ChatModelException">The model failed; the question stays saved without an answer.</exception>
    /// <exception cref="ConversationConflictException">Another request added a message to this conversation meanwhile.</exception>
    /// <exception cref="EmbeddingModelException">The documents could not be searched: the embedding model failed.</exception>
    /// <exception cref="KnowledgeIndexException">The documents could not be searched: the index failed.</exception>
    /// <exception cref="MessageTooLongForDocumentsException">No document passage fits next to the message.</exception>
    public async IAsyncEnumerable<ReplyUpdate> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var answer = new StringBuilder();
        var rounds = new List<GenerationStats>();
        var requested = new List<ChatToolCall>();

        // Disposed however the stream ends: finished, failed, or abandoned by the caller.
        using var busy = _chatActivity.BeginReply();
        var choice = await ChooseSourceAsync(cancellationToken);
        var pick = choice.Pick;
        if (pick.Stats is { } pickStats)
        {
            rounds.Add(pickStats);
        }

        var connectorLabel = _requests.LabelOf(pick.Source, pick.ConnectorId);
        yield return new ReplySourceChosen(pick.Source, pick.ChosenBy, choice.SearchFailure, pick.ConnectorId, connectorLabel);

        var prepared = await _requests.PrepareAsync(_conversation, Model, pick.Source, pick.ConnectorId, choice.Passages, cancellationToken);
        if (prepared.Sources is { } sources)
        {
            yield return new ReplySourcesFound(sources);
        }

        var used = prepared.Tools is null ? null : new List<MessageToolCall>();
        var firstRound = prepared.Tools is null ? prepared.Request : await QuestionAloneAsync(prepared, rounds, cancellationToken);
        await foreach (var text in StreamRoundAsync(firstRound, answer, rounds, requested, cancellationToken))
        {
            yield return text;
        }

        if (requested.Count > 0)
        {
            var results = new List<ChatToolResult>();
            foreach (var toolCall in requested)
            {
                var result = await prepared.Tools!.Toolbox.RunAsync(toolCall, cancellationToken);
                results.Add(result);
                var record = new MessageToolCall(toolCall.Name, toolCall.Arguments, result.Succeeded, result.RecordCount, result.Chart);
                used!.Add(record);
                yield return new ReplyToolCalled(record);
            }

            await foreach (var text in StreamRoundAsync(AnswerRound(firstRound, prepared.Tools!, results), answer, rounds, requested, cancellationToken))
            {
                yield return text;
            }
        }

        yield return new ReplyFinished(await SaveAnswerAsync(answer.ToString(), Total(rounds), prepared.Sources, used, pick), connectorLabel);
    }

    /// <summary>
    /// The source the request named, or the one the model picks from the question, the previous reply's source and,
    /// when documents are ready, the passage closest to the question.
    /// </summary>
    private async Task<SourceChoice> ChooseSourceAsync(CancellationToken cancellationToken)
    {
        if (_requestedSource is { } requested)
        {
            return new SourceChoice(
                new AnswerSourcePick(requested, AnswerSourceChosenBy.Request, Stats: null, _requestedConnector), Passages: null, SearchFailure: null);
        }

        var message = _conversation.Messages[^1].Content;
        var documentsReady = await _requests.DocumentsReadyAsync(cancellationToken);
        IReadOnlyList<KnowledgeSearchResult>? passages = null;
        Exception? searchFailure = null;
        if (documentsReady)
        {
            try
            {
                passages = await _requests.SearchDocumentsAsync(message, cancellationToken);
            }
            catch (Exception exception) when (exception is EmbeddingModelException or KnowledgeIndexException)
            {
                // The picker chooses without the closest passage, so HR questions are still answered. If it picks the
                // documents, they are searched again and that failure ends the reply. The caller logs this one.
                searchFailure = exception;
            }
        }

        var question = new PickerQuestion(
            message, _conversation.PreviousAnswerSource, _conversation.PreviousAnswerConnector, documentsReady, passages);
        var pick = await _picker.PickAsync(question, Model, cancellationToken);
        return new SourceChoice(pick, passages, searchFailure);
    }

    /// <summary>
    /// One request to the model: streams its text, adds it to <paramref name="answer"/>, and collects the tool
    /// calls (only when the request offered tools) and the round's cost.
    /// </summary>
    private async IAsyncEnumerable<ReplyText> StreamRoundAsync(
        ChatRequest request,
        StringBuilder answer,
        List<GenerationStats> rounds,
        List<ChatToolCall> toolCalls,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var update in _chatModel.StreamReplyAsync(request, cancellationToken))
        {
            if (update is ChatTextDelta delta)
            {
                answer.Append(delta.Text);
                yield return new ReplyText(delta.Text);
            }
            else if (update is ChatToolCallRequested toolCall && request.Tools is not null)
            {
                toolCalls.Add(toolCall.ToolCall);
            }
            else if (update is ChatCompleted completed)
            {
                rounds.Add(completed.Stats);
                yield break;
            }
        }
    }

    /// <summary>
    /// The first round with tools: the system prompt and the question alone. A follow-up is first rewritten from
    /// the conversation's exchanges of the same answer source into a question that stands on its own; that round's
    /// cost is counted, its text is not shown.
    /// </summary>
    private async Task<ChatRequest> QuestionAloneAsync(PreparedReply prepared, List<GenerationStats> rounds, CancellationToken cancellationToken)
    {
        var request = prepared.Request;
        var question = request.Messages[^1].Content;
        var history = FollowUpQuestion.SameSource(_conversation.Messages, [.. prepared.Tools!.Toolbox.Tools.Select(tool => tool.Name)]);
        if (FollowUpQuestion.IsNeeded(history))
        {
            var reply = new StringBuilder();
            await foreach (var update in _chatModel.StreamReplyAsync(FollowUpQuestion.Request(request, history), cancellationToken))
            {
                if (update is ChatTextDelta delta)
                {
                    reply.Append(delta.Text);
                }
                else if (update is ChatCompleted completed)
                {
                    rounds.Add(completed.Stats);
                    break;
                }
            }

            question = FollowUpQuestion.Read(reply.ToString(), question);
        }

        return request.Continue([request.Messages[0], new ChatTurn(ChatRole.User, question)], request.Tools);
    }

    /// <summary>The first round's question without tools, its system prompt replaced by one holding the results.</summary>
    private static ChatRequest AnswerRound(ChatRequest firstRound, ToolUse tools, IReadOnlyList<ChatToolResult> results) =>
        firstRound.Continue(
            [new ChatTurn(ChatRole.System, tools.AnsweringPrompt(results)), .. firstRound.Messages.Skip(1)], // [0] is the system prompt
            tools: null);

    /// <summary>The cost of the whole reply: every round's tokens and time added up.</summary>
    private static GenerationStats Total(List<GenerationStats> rounds) =>
        rounds.Count == 1
            ? rounds[0]
            : new GenerationStats(
                rounds.Sum(stats => stats.PromptTokens),
                rounds.Sum(stats => stats.CompletionTokens),
                TimeSpan.FromTicks(rounds.Sum(stats => stats.Duration.Ticks)));

    /// <summary>The answer source, the passages searched for the picker (reused if it picks the documents), and why that search failed.</summary>
    private sealed record SourceChoice(AnswerSourcePick Pick, IReadOnlyList<KnowledgeSearchResult>? Passages, Exception? SearchFailure);

    private async Task<Message> SaveAnswerAsync(
        string answer,
        GenerationStats stats,
        IReadOnlyList<MessageSource>? sources,
        IReadOnlyList<MessageToolCall>? toolCalls,
        AnswerSourcePick pick)
    {
        if (string.IsNullOrWhiteSpace(answer))
        {
            throw new ChatModelException(ChatModelError.Failed, "The model finished without writing a reply.");
        }

        var message = _conversation.AddAssistantMessage(
            answer, Model, stats, _timeProvider.GetUtcNow(), sources, toolCalls, pick.Source, pick.ConnectorId);

        // The answer is complete: store it even if the user closed the page in the last millisecond.
        await _repository.SaveChangesAsync(CancellationToken.None);
        return message;
    }
}
