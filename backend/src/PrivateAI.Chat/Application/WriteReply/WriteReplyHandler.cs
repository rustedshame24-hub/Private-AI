using System.Runtime.CompilerServices;
using System.Text;
using Mediator;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Diagnostics;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>
/// Use case "the model answers a saved question". Streaming the answer and saving it are one step, so a reply is stored
/// only when it arrived completely.
/// </summary>
public sealed class WriteReplyHandler(
    IChatUnitOfWork unitOfWork,
    IChatModel chatModel,
    ChatActivity chatActivity,
    AnswerSources sources,
    ReplyRequests requests,
    AnswerSourcePicker picker,
    ToolRunner toolRunner,
    IRewriteLog rewriteLog,
    TimeProvider timeProvider) : IStreamCommandHandler<WriteReplyCommand, ReplyUpdate>
{
    /// <summary>
    /// Streams the answer piece by piece, then saves it and reports <see cref="ReplyFinished"/>. While it
    /// streams, <see cref="ChatActivity"/> counts the chat as busy, so document indexing waits.
    /// </summary>
    /// <remarks>
    /// First the answer source: the one the request named, the one the message goes on with (<see cref="MessageContext"/>), or
    /// the one the model picks in a round that is not shown (<see cref="AnswerSourcePicker"/>), reported as
    /// <see cref="ReplySourceChosen"/>. Before the picker, each source may
    /// look at the question; what it found is told to the picker and given back to the source that is picked.
    /// The passages the source found are then sent (<see cref="ReplySourcesFound"/>), or its tools offered.
    /// With tools the reply may take two rounds. In the first the model may call them; each call is run and
    /// reported as <see cref="ReplyToolCalled"/>. The second offers no tools: the same question with the
    /// results in the system prompt (see <see cref="IChatToolbox.AnswerInstructions"/>), and the model answers.
    /// Both get the question alone, without the history: a follow-up such as "bikin pie" is first rewritten into
    /// a question that stands on its own (<see cref="FollowUpQuestion"/>), in a round that is not shown; a rewrite
    /// the source's toolbox refuses takes one round more. A new question is not rewritten: the model would add conditions
    /// of the earlier one. When a message may be either, the reply asks which (<see cref="AskedBack"/>) and nothing is looked
    /// up; the letter the user answers with needs no picker and no rewrite. A source that searches text gets a follow-up together
    /// with the question before it instead (<see cref="IAnswerSource.RelateToLast"/>), and so does the model. A message that only
    /// asks what can be asked needs neither the rewrite nor the first round: the toolbox names the call itself
    /// (<see cref="IChatToolbox.HelpCall"/>). A question no document answers takes no round at all: the application says so.
    /// </remarks>
    /// <exception cref="ChatModelException">The model failed; the question stays saved without an answer.</exception>
    /// <exception cref="ConversationConflictException">Another request added a message to this conversation meanwhile.</exception>
    /// <exception cref="EmbeddingModelException">The documents could not be searched: the embedding model failed.</exception>
    /// <exception cref="KnowledgeIndexException">The documents could not be searched: the index failed.</exception>
    /// <exception cref="Sources.MessageTooLongForDocumentsException">No document passage fits next to the message.</exception>
    public async IAsyncEnumerable<ReplyUpdate> Handle(
        WriteReplyCommand command, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var reply = command.Reply;
        var answer = new StringBuilder();
        var rounds = new List<GenerationStats>();
        var requested = new List<ChatToolCall>();

        // Disposed however the stream ends: finished, failed, or abandoned by the caller.
        using var busy = chatActivity.BeginReply();
        var context = MessageContext.Read(reply.Conversation, sources, Today);
        var choice = await ChooseSourceAsync(reply, context, cancellationToken);
        if (choice.Stats is { } pickStats)
        {
            rounds.Add(pickStats);
        }

        var source = choice.Source.Info.Id;
        var label = sources.LabelOf(source)!;
        yield return new ReplySourceChosen(source, choice.ChosenBy, label, choice.HintFailure);

        var kind = context.KindFor(choice.Source);
        if (kind is MessageKind.New or MessageKind.OtherTopic or MessageKind.Choice || (kind == MessageKind.FollowUp && choice.Source.Questions is null))
        {
            rewriteLog.Write(new RewriteRun(kind, RewriteOutcome.NotNeeded, []));
        }

        var preparedReply = await requests.PrepareAsync(reply.Conversation, reply.Model, choice.Source, choice.Hint, context.GoesOnFrom(choice.Source), cancellationToken);
        if (preparedReply.Question is { } searched)
        {
            await SaveQuestionAsync(reply.Conversation, searched, cancellationToken);
        }

        if (preparedReply.Sources is { } passages)
        {
            yield return new ReplySourcesFound(passages);
        }

        if (preparedReply is WrittenReply written)
        {
            yield return new ReplyText(written.Text);
            yield return new ReplyFinished(await SaveAnswerAsync(reply, written.Text, Total(rounds), written.Sources, toolCalls: null, source), label);
            yield break;
        }

        var prepared = (ModelReply)preparedReply;
        var looksNothingUp = prepared is { Sources: null, Tools: null };
        var missing = looksNothingUp && !string.IsNullOrEmpty(choice.Missing) ? $"{choice.Missing}\n\n" : "";
        if (missing.Length > 0)
        {
            yield return new ReplyText(missing);
        }

        var used = prepared.Tools is null ? null : new List<MessageToolCall>();
        var help = prepared.Tools?.Toolbox.HelpCall(prepared.Request.Messages[^1].Content);
        var firstRound = prepared.Request;
        if (help is not null)
        {
            firstRound = QuestionAlone(prepared.Request, prepared.Request.Messages[^1].Content);
            requested.Add(help);
        }
        else if (prepared.Tools is not null)
        {
            var (asked, choices) = await QuestionAsync(kind, choice.Source, context, prepared, rounds, cancellationToken);
            if (choices is not null)
            {
                var text = AskedBack.Text(choices);
                yield return new ReplyText(text);
                yield return new ReplyFinished(await SaveAnswerAsync(reply, text, Total(rounds), prepared.Sources, used, source, choices), label);
                yield break;
            }

            firstRound = QuestionAlone(prepared.Request, asked);
            await SaveQuestionAsync(reply.Conversation, asked, cancellationToken);
        }

        if (help is null)
        {
            await foreach (var text in StreamRoundAsync(firstRound, answer, rounds, requested, cancellationToken))
            {
                yield return text;
            }
        }

        if (requested.Count > 0)
        {
            var question = new AskedQuestion(firstRound.Messages[^1].Content, prepared.Tools!.Today);
            var results = new List<ChatToolResult>();
            foreach (var toolCall in requested)
            {
                var result = await toolRunner.RunAsync(source, prepared.Tools.Toolbox, toolCall, question, cancellationToken);
                results.Add(result);
                var record = new MessageToolCall(toolCall.Name, result.Arguments ?? toolCall.Arguments, result.Succeeded, result.RecordCount, result.Chart);
                used!.Add(record);
                yield return new ReplyToolCalled(record, result.LeftOut);
            }

            await foreach (var text in StreamRoundAsync(AnswerRound(firstRound, prepared.Tools, results), answer, rounds, requested, cancellationToken))
            {
                yield return text;
            }
        }

        // Only in front of an answer: without one the model failed.
        var modelText = answer.ToString();
        var check = prepared.Sources is { Count: > 0 } read
            ? PassageCheck.Of(modelText, read, prepared.Question ?? reply.Conversation.Messages[^1].Content)
            : null;
        var saved = await SaveAnswerAsync(
            reply, string.IsNullOrWhiteSpace(modelText) ? modelText : missing + modelText, Total(rounds), prepared.Sources, used, source, check: check);
        yield return new ReplyFinished(saved, label);
    }

    /// <summary>The user's date.</summary>
    private DateOnly Today => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    /// <summary>
    /// The source the request named, the one the message goes on with, or the one the model picks from the question, the
    /// previous reply's source and what the offered sources found for the question.
    /// </summary>
    private async Task<SourceChoice> ChooseSourceAsync(PendingReply reply, MessageContext context, CancellationToken cancellationToken)
    {
        if (reply.RequestedSource is { } requested)
        {
            var named = sources.Find(requested)
                ?? throw new InvalidOperationException($"Answer source '{requested}' was accepted but is not registered.");
            return new SourceChoice(named, AnswerSourceChosenBy.Request, Stats: null, Hint: null, HintFailure: null);
        }

        var offered = await sources.OfferedAsync(cancellationToken);
        if (context.StaysWith(offered) is { } same)
        {
            return new SourceChoice(same, AnswerSourceChosenBy.Conversation, Stats: null, Hint: null, HintFailure: null);
        }

        var message = reply.Conversation.Messages[^1].Content;
        var hints = new Dictionary<SourceId, SourceHint>();
        foreach (var source in offered)
        {
            if (await source.FindHintAsync(message, context.GoesOnFrom(source, clearly: true), cancellationToken) is { } hint)
            {
                hints.Add(source.Info.Id, hint);
            }
        }

        var lines = hints.Values.Select(hint => hint.PickerLine).OfType<string>().ToList();
        var pick = await picker.PickAsync(
            new PickerQuestion(message, reply.Conversation.PreviousAnswerSource, lines), reply.Model, cancellationToken);
        return new SourceChoice(
            sources.Find(pick.Source)!,
            pick.ChosenBy,
            pick.Stats,
            hints.GetValueOrDefault(pick.Source),
            hints.Values.Select(hint => hint.Failure).FirstOrDefault(failure => failure is not null),
            string.Join(' ', hints.Values.Select(hint => hint.Missing).OfType<string>()));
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
        await foreach (var update in chatModel.StreamReplyAsync(request, cancellationToken))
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
    /// The new message as a question that stands on its own: a follow-up completed by the model, in a round whose cost is
    /// counted and whose text is not shown; any other as typed. For a message that may be either, the questions the user is
    /// asked to choose from instead.
    /// </summary>
    private async Task<(string Question, IReadOnlyList<MessageChoice>? Choices)> QuestionAsync(
        MessageKind kind,
        IAnswerSource source,
        MessageContext context,
        ModelReply prepared,
        List<GenerationStats> rounds,
        CancellationToken cancellationToken)
    {
        if (kind is not (MessageKind.FollowUp or MessageKind.Unclear))
        {
            return (context.QuestionFor(kind, source), null);
        }

        var (completed, outcome, problems) = await CompletedAsync(kind, source.Questions!, context.Earlier!.Text, prepared, rounds, cancellationToken);
        completed ??= context.CompletedByCode(source);
        var choices = kind == MessageKind.Unclear && completed is not null ? context.ChoicesFor(source, completed) : null;
        rewriteLog.Write(new RewriteRun(kind, outcome, problems, AskedBack: choices is not null));
        return (completed ?? context.QuestionFor(kind, source), choices);
    }

    /// <summary>Keeps what the message is answered as, before the answer is written, for the message after this one.</summary>
    private async Task SaveQuestionAsync(Conversation conversation, string question, CancellationToken cancellationToken)
    {
        conversation.AnswerLastMessageAs(question);
        if (conversation.Messages[^1].StandaloneQuestion is not null)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>The system prompt and one question, without the history.</summary>
    private static ChatRequest QuestionAlone(ChatRequest request, string question) =>
        request.Continue([request.Messages[0], new ChatTurn(ChatRole.User, question)], request.Tools);

    /// <summary>
    /// What the model completes the follow-up into, or <c>null</c> when it cannot be used. The toolbox holds the rewrite
    /// against the message, and the source against the earlier question; one that is refused is asked for once more, with what
    /// is wrong with it.
    /// </summary>
    /// <remarks>
    /// After a second refusal the code puts the two questions together (<see cref="MessageContext.CompletedByCode"/>), which reads
    /// worse but loses nothing. When it cannot, the message is asked as a question of its own: it says less than the user meant,
    /// while a rewrite that lost "tidak hadir" says something else, and nobody notices. A follow-up that only misses a condition
    /// of the earlier question is used all the same, as it may have been replaced.
    /// </remarks>
    private async Task<(string? Question, RewriteOutcome Outcome, IReadOnlyList<RewriteProblemKind> Problems)> CompletedAsync(
        MessageKind kind,
        IQuestionReader questions,
        string earlier,
        ModelReply prepared,
        List<GenerationStats> rounds,
        CancellationToken cancellationToken)
    {
        var message = prepared.Request.Messages[^1].Content;
        var toolbox = prepared.Tools!.Toolbox;
        var ask = FollowUpQuestion.Request(prepared.Request, earlier, message, toolbox.FollowUp);
        if (FollowUpQuestion.Read(await ReplyAsync(ask, rounds, cancellationToken)) is not { } first)
        {
            return (null, RewriteOutcome.None, []);
        }

        var problems = ProblemsOf(first);
        if (problems.Count == 0)
        {
            return (first, RewriteOutcome.Used, []);
        }

        var again = FollowUpQuestion.Read(await ReplyAsync(FollowUpQuestion.Retry(ask, first, problems), rounds, cancellationToken));
        var problemsAgain = again is null ? [] : ProblemsOf(again);
        IReadOnlyList<RewriteProblemKind> kinds = [.. problems.Concat(problemsAgain).Select(problem => problem.Kind).Distinct()];
        var onlyMisses = kind == MessageKind.FollowUp && problemsAgain.All(problem => problem.Kind == RewriteProblemKind.LostCondition);
        return again is not null && (problemsAgain.Count == 0 || onlyMisses)
            ? (again, RewriteOutcome.UsedAfterRefusal, kinds)
            : (null, RewriteOutcome.RefusedTwice, kinds);

        IReadOnlyList<RewriteProblem> ProblemsOf(string rewritten)
        {
            var rewrite = new FollowUpRewrite(message, rewritten, earlier, prepared.Tools.Today);
            return [.. toolbox.RewriteProblems(rewrite), .. questions.LostFromEarlier(rewrite)];
        }
    }

    /// <summary>The model's whole reply to a request that is not shown; its cost is counted.</summary>
    private async Task<string> ReplyAsync(ChatRequest request, List<GenerationStats> rounds, CancellationToken cancellationToken)
    {
        var reply = new StringBuilder();
        await foreach (var update in chatModel.StreamReplyAsync(request, cancellationToken))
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

        return reply.ToString();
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

    /// <param name="Stats">What the picker round cost; <c>null</c> when the request named the source.</param>
    /// <param name="Hint">What the source found for the question before it was picked.</param>
    /// <param name="HintFailure">Why a source, not necessarily this one, could not look.</param>
    /// <param name="Missing">What the sources do not have, said above a reply for which nothing is looked up (<see cref="SourceHint.Missing"/>).</param>
    private sealed record SourceChoice(
        IAnswerSource Source,
        AnswerSourceChosenBy ChosenBy,
        GenerationStats? Stats,
        SourceHint? Hint,
        Exception? HintFailure,
        string? Missing = null);

    private async Task<Message> SaveAnswerAsync(
        PendingReply reply,
        string answer,
        GenerationStats stats,
        IReadOnlyList<MessageSource>? sources,
        IReadOnlyList<MessageToolCall>? toolCalls,
        SourceId answerSource,
        IReadOnlyList<MessageChoice>? choices = null,
        MessageCheck? check = null)
    {
        if (string.IsNullOrWhiteSpace(answer))
        {
            throw new ChatModelException(ChatModelError.Failed, "The model finished without writing a reply.");
        }

        var message = reply.Conversation.AddAssistantMessage(
            answer, reply.Model, stats, timeProvider.GetUtcNow(), sources, toolCalls, answerSource, CurrentTrace.Id, choices, check);

        // The answer is complete: store it even if the user closed the page in the last millisecond.
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        return message;
    }
}
