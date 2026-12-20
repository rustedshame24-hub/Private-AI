using System.Runtime.CompilerServices;
using System.Text;
using PrivateAI.Application.Conversations;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>
/// A question that is saved and waiting for the model's answer. Streaming the answer and saving
/// it are one step, so a reply is stored only when it arrived completely.
/// </summary>
public sealed class PendingReply
{
    private readonly Conversation _conversation;
    private readonly ChatRequest _request;
    private readonly IChatModel _chatModel;
    private readonly IConversationRepository _repository;
    private readonly ChatActivity _chatActivity;
    private readonly TimeProvider _timeProvider;
    private readonly ToolUse? _tools;

    internal PendingReply(
        Conversation conversation,
        ChatRequest request,
        IChatModel chatModel,
        IConversationRepository repository,
        ChatActivity chatActivity,
        TimeProvider timeProvider,
        IReadOnlyList<MessageSource>? sources = null,
        ToolUse? tools = null)
    {
        _conversation = conversation;
        _request = request;
        _chatModel = chatModel;
        _repository = repository;
        _chatActivity = chatActivity;
        _timeProvider = timeProvider;
        UserMessageId = conversation.Messages[^1].Id;
        Sources = sources;
        _tools = tools;
    }

    public Guid ConversationId => _conversation.Id;

    public string Title => _conversation.Title;

    public Guid UserMessageId { get; }

    public string Model => _request.Model;

    /// <summary>
    /// Passages the model was given, in citation order; empty when the documents were searched without a
    /// match; <c>null</c> when the knowledge base is not used. Saved with the reply.
    /// </summary>
    public IReadOnlyList<MessageSource>? Sources { get; }

    /// <summary>
    /// Streams the answer piece by piece, then saves it and reports <see cref="ReplyFinished"/>. While it
    /// streams, <see cref="ChatActivity"/> counts the chat as busy, so document indexing waits.
    /// </summary>
    /// <remarks>
    /// With tools the reply may take two rounds. In the first the model may call them; each call is run and
    /// reported as <see cref="ReplyToolCalled"/>. The second offers no tools: the same question with the
    /// results in the system prompt (see <see cref="IChatToolbox.AnswerInstructions"/>), and the model answers.
    /// Both get the question alone, without the history: a follow-up such as "bikin pie" is first rewritten into
    /// a question that stands on its own (<see cref="FollowUpQuestion"/>), in a round that is not shown.
    /// </remarks>
    /// <exception cref="ChatModelException">The model failed; the question stays saved without an answer.</exception>
    /// <exception cref="ConversationConflictException">Another request added a message to this conversation meanwhile.</exception>
    public async IAsyncEnumerable<ReplyUpdate> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var answer = new StringBuilder();
        var rounds = new List<GenerationStats>();
        var requested = new List<ChatToolCall>();
        var used = _tools is null ? null : new List<MessageToolCall>();

        // Disposed however the stream ends: finished, failed, or abandoned by the caller.
        using var busy = _chatActivity.BeginReply();
        var firstRound = _tools is null ? _request : await QuestionAloneAsync(rounds, cancellationToken);
        await foreach (var text in StreamRoundAsync(firstRound, answer, rounds, requested, cancellationToken))
        {
            yield return text;
        }

        if (requested.Count > 0)
        {
            var results = new List<ChatToolResult>();
            foreach (var toolCall in requested)
            {
                var result = await _tools!.Toolbox.RunAsync(toolCall, cancellationToken);
                results.Add(result);
                var record = new MessageToolCall(toolCall.Name, toolCall.Arguments, result.Succeeded, result.RecordCount, result.Chart);
                used!.Add(record);
                yield return new ReplyToolCalled(record);
            }

            await foreach (var text in StreamRoundAsync(AnswerRound(firstRound, results), answer, rounds, requested, cancellationToken))
            {
                yield return text;
            }
        }

        yield return new ReplyFinished(await SaveAnswerAsync(answer.ToString(), Total(rounds), used));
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
    private async Task<ChatRequest> QuestionAloneAsync(List<GenerationStats> rounds, CancellationToken cancellationToken)
    {
        var question = _request.Messages[^1].Content;
        var history = FollowUpQuestion.SameSource(_conversation.Messages, [.. _tools!.Toolbox.Tools.Select(tool => tool.Name)]);
        if (FollowUpQuestion.IsNeeded(history))
        {
            var reply = new StringBuilder();
            await foreach (var update in _chatModel.StreamReplyAsync(FollowUpQuestion.Request(_request, history), cancellationToken))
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

        return _request.Continue([_request.Messages[0], new ChatTurn(ChatRole.User, question)], _request.Tools);
    }

    /// <summary>The first round's question without tools, its system prompt replaced by one holding the results.</summary>
    private ChatRequest AnswerRound(ChatRequest firstRound, IReadOnlyList<ChatToolResult> results) =>
        firstRound.Continue(
            [new ChatTurn(ChatRole.System, _tools!.AnsweringPrompt(results)), .. firstRound.Messages.Skip(1)], // [0] is the system prompt
            tools: null);

    /// <summary>The cost of the whole reply: every round's tokens and time added up.</summary>
    private static GenerationStats Total(List<GenerationStats> rounds) =>
        rounds.Count == 1
            ? rounds[0]
            : new GenerationStats(
                rounds.Sum(stats => stats.PromptTokens),
                rounds.Sum(stats => stats.CompletionTokens),
                TimeSpan.FromTicks(rounds.Sum(stats => stats.Duration.Ticks)));

    private async Task<Message> SaveAnswerAsync(string answer, GenerationStats stats, IReadOnlyList<MessageToolCall>? toolCalls)
    {
        if (string.IsNullOrWhiteSpace(answer))
        {
            throw new ChatModelException(ChatModelError.Failed, "The model finished without writing a reply.");
        }

        var message = _conversation.AddAssistantMessage(answer, _request.Model, stats, _timeProvider.GetUtcNow(), Sources, toolCalls);

        // The answer is complete: store it even if the user closed the page in the last millisecond.
        await _repository.SaveChangesAsync(CancellationToken.None);
        return message;
    }
}
