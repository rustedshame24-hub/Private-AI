using System.Runtime.CompilerServices;
using System.Text;
using Mediator;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Diagnostics;
using PrivateAI.SharedKernel.Search;
using PrivateAI.SharedKernel.Tables;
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
    IAnswerTraceLog traceLog,
    AnswerVersions versions,
    TimeProvider timeProvider) : IStreamCommandHandler<WriteReplyCommand, ReplyUpdate>
{
    // A table without a lookup is made up.
    private const string NothingLookedUp = "Datanya tidak ditemukan. Coba tulis pertanyaannya dengan kata lain.";

    /// <summary>
    /// Streams the answer piece by piece, then saves it and reports <see cref="ReplyFinished"/>. While it
    /// streams, <see cref="ChatActivity"/> counts the chat as busy, so document indexing waits.
    /// </summary>
    /// <remarks>
    /// First the answer source: the one the request named, the one the words of the message point at
    /// (<see cref="IAnswerSource.IsMeantBy"/>) or go on with (<see cref="MessageContext"/>), or the one the model picks in a round that is not shown (<see cref="AnswerSourcePicker"/>), reported as
    /// <see cref="ReplySourceChosen"/>. Before the picker, each source may
    /// look at the question; what it found is told to the picker and given back to the source that is picked.
    /// The passages or the conversations the source found are then sent (<see cref="ReplySourcesFound"/>,
    /// <see cref="ReplyConversationsFound"/>), or its tools offered. What the user wants to be remembered goes along when it matters
    /// (<see cref="ReplyNotesUsed"/>), except to a source of data.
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
    /// (<see cref="IChatToolbox.HelpCall"/>). When the source knows what to say, such as that no document answers the question, no
    /// round is needed at all (<see cref="WrittenAnswer"/>).
    /// How it went is saved with the reply, or without one when it failed or was stopped (<see cref="AnswerTrace"/>).
    /// </remarks>
    /// <exception cref="ChatModelException">The model failed; the question stays saved without an answer.</exception>
    /// <exception cref="ConversationConflictException">Another request added a message to this conversation meanwhile.</exception>
    /// <exception cref="EmbeddingModelException">The documents could not be searched: the embedding model failed.</exception>
    /// <exception cref="SearchIndexException">The documents could not be searched: the index failed.</exception>
    /// <exception cref="Sources.MessageTooLongForDocumentsException">No document passage fits next to the message.</exception>
    public async IAsyncEnumerable<ReplyUpdate> Handle(
        WriteReplyCommand command, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var notes = new ReplyNotes(command.Reply.Model, versions, timeProvider);
        Exception? failure = null;

        // Disposed however the stream ends: finished, failed, or abandoned by the caller.
        using var busy = chatActivity.BeginReply();
        var updates = WriteAsync(command.Reply, notes, cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                try
                {
                    if (!await updates.MoveNextAsync())
                    {
                        break;
                    }
                }
                catch (Exception exception)
                {
                    failure = exception;
                    throw;
                }

                yield return updates.Current;
            }
        }
        finally
        {
            await updates.DisposeAsync(); // ends the step it was in, which the trace then has
            if (!notes.HasEnded)
            {
                await SaveWhyUnansweredAsync(command.Reply, notes, failure, cancellationToken);
            }
        }
    }

    private async IAsyncEnumerable<ReplyUpdate> WriteAsync(
        PendingReply reply, ReplyNotes notes, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var answer = new StringBuilder();
        var rounds = new ModelRounds(chatModel, notes);
        var requested = new List<ChatToolCall>();

        var context = MessageContext.Read(reply.Conversation, sources, Today);
        var choice = await ChooseSourceAsync(reply, context, notes, cancellationToken);
        rounds.Count(choice.Stats);
        var source = choice.Source.Info.Id;
        var label = sources.LabelOf(source)!;
        notes.Chose(source, choice.ChosenBy, choice.HintFailure);
        yield return new ReplySourceChosen(source, choice.ChosenBy, label, choice.HintFailure);

        var kind = context.KindFor(choice.Source);
        notes.Kind = kind;
        if (kind is MessageKind.New or MessageKind.OtherTopic or MessageKind.Choice || (kind == MessageKind.FollowUp && choice.Source.Questions is null))
        {
            rewriteLog.Write(new RewriteRun(kind, RewriteOutcome.NotNeeded, []));
        }

        var preparedReply = await notes.DoAsync(
            AnswerStepKind.Prepare,
            () => requests.PrepareAsync(
                reply.Conversation, reply.Model, choice.Source, choice.Hint, context.GoesOnFrom(choice.Source), context.About, reply.IsTried, cancellationToken));
        if (preparedReply.Question is { } searched)
        {
            await SaveQuestionAsync(reply.Conversation, searched, cancellationToken);
        }

        if (preparedReply.Sources is { } passages)
        {
            yield return new ReplySourcesFound(passages);
        }

        if (preparedReply.Conversations is { } conversations)
        {
            yield return new ReplyConversationsFound(conversations);
        }

        if (preparedReply is { Notes: not null } or { NotesFailure: not null })
        {
            yield return new ReplyNotesUsed(preparedReply.Notes ?? new NotesOfReply([]), preparedReply.NotesFailure);
        }

        if (preparedReply is WrittenReply written)
        {
            if (!written.IsFound)
            {
                notes.Found(AnswerProblem.NotFound);
            }

            yield return new ReplyText(written.Text);
            var outcome = written.IsFound ? AnswerOutcome.Answered : AnswerOutcome.NotFound;
            yield return Finished(await SaveAnswerAsync(reply, written.Text, rounds, notes, outcome, written, toolCalls: null), label);
            yield break;
        }

        var prepared = (ModelReply)preparedReply;
        notes.Temperature = prepared.Request.Temperature;
        notes.SummarisedMessages = prepared.SummarisedMessages;
        var looksNothingUp = prepared is { Sources: null, Conversations: null, Tools: null };
        var missing = looksNothingUp && !string.IsNullOrEmpty(choice.Missing) ? $"{choice.Missing}\n\n" : "";
        if (missing.Length > 0)
        {
            notes.Found(AnswerProblem.NotFound);
            yield return new ReplyText(missing);
        }

        var used = prepared.Tools is null ? null : new List<MessageToolCall>();
        var tables = new List<DataTable?>(); // of each of them, what the user is shown
        var unshown = new List<DataTable?>(); // what there is instead when the model types a table itself
        var results = new List<ChatToolResult>();
        var help = prepared.Tools?.Toolbox.HelpCall(prepared.Request.Messages[^1].Content);
        var typed = prepared.Tools is null || help is not null ? null : new TypedTables(); // what can be asked is no data
        var firstRound = prepared.Request;
        if (help is not null)
        {
            firstRound = QuestionAlone(prepared.Request, prepared.Request.Messages[^1].Content);
            requested.Add(help);
        }
        else if (prepared.Tools is not null)
        {
            var (asked, choices) = await QuestionAsync(kind, choice.Source, context, prepared, rounds, notes, cancellationToken);
            if (choices is not null)
            {
                var text = AskedBack.Text(choices);
                yield return new ReplyText(text);
                yield return Finished(await SaveAnswerAsync(reply, text, rounds, notes, AnswerOutcome.AskedBack, prepared, used, choices), label);
                yield break;
            }

            firstRound = QuestionAlone(prepared.Request, asked);
            await SaveQuestionAsync(reply.Conversation, asked, cancellationToken);
        }

        if (help is null)
        {
            await foreach (var text in rounds.StreamAsync(firstRound, requested, cancellationToken))
            {
                answer.Append(text);
                if ((typed is null ? text : typed.Pass(text)) is { Length: > 0 } shown)
                {
                    yield return new ReplyText(shown);
                }
            }
        }

        if (requested.Count > 0)
        {
            var question = new AskedQuestion(firstRound.Messages[^1].Content, prepared.Tools!.Today);
            var onlyTheModelHasIt = false;
            foreach (var toolCall in requested)
            {
                var result = await notes.DoAsync(
                    AnswerStepKind.RunTool, () => toolRunner.RunAsync(source, prepared.Tools.Toolbox, toolCall, question, cancellationToken));
                if (!result.Succeeded)
                {
                    notes.Found(AnswerProblem.ToolFailed);
                }

                var record = new MessageToolCall(toolCall.Name, result.Arguments ?? toolCall.Arguments, result.Succeeded, result.RecordCount, result.Chart)
                {
                    KeyNumber = result.KeyNumber,
                    HadTable = false,
                };
                // What a model asks in several calls can come down to the same one, which is answered and shown once.
                if (used!.Exists(record.AsksTheSameAs))
                {
                    continue;
                }

                var table = TableChoice.ShownWith(reply.Conversation.Messages[^1].Content, question.Text, result);
                record = table is null ? record : record.Showing(table);
                results.Add(result with { Table = table });
                onlyTheModelHasIt |= TableChoice.OnlyTheModelHasIt(result);
                unshown.Add(table is null && TableChoice.MayBeShownInstead(reply.Conversation.Messages[^1].Content, result) ? result.Table : null);
                used.Add(record);
                tables.Add(table);
                yield return new ReplyToolCalled(sources.Show(source, record, question.Today, table), result.LeftOut);
            }

            typed = onlyTheModelHasIt ? null : typed;
            await foreach (var text in rounds.StreamAsync(AnswerRound(firstRound, prepared.Tools, results), requested, cancellationToken))
            {
                answer.Append(text);
                if ((typed is null ? text : typed.Pass(text)) is { Length: > 0 } shown)
                {
                    yield return new ReplyText(shown);
                }
            }
        }

        // Only in front of an answer: without one the model failed.
        var modelText = answer.ToString();
        if (typed is not null && TypedTables.Without(modelText) is var withoutTables && withoutTables != modelText)
        {
            // Its rows were not all there, so they are shown by the code, also when there are only a few.
            for (var index = 0; index < used!.Count; index++)
            {
                if (unshown[index] is { } instead)
                {
                    (tables[index], used[index]) = (instead, used[index].Showing(instead));
                }
            }

            modelText = withoutTables.Length > 0 ? withoutTables : WhatWasFound(source, used, tables, prepared.Tools!.Today);
        }

        if (typed?.Rest() is { Length: > 0 } rest)
        {
            yield return new ReplyText(rest);
        }

        var check = prepared.Cited is { Count: > 0 } read
            ? PassageCheck.Of(modelText, read, $"{prepared.Question ?? reply.Conversation.Messages[^1].Content}\n{prepared.Remembered}".TrimEnd())
            : null;
        if (check is { Numbers.Count: > 0 } or { Citations.Count: > 0 })
        {
            notes.Found(AnswerProblem.NeedsCheck);
        }

        var saved = await SaveAnswerAsync(
            reply,
            string.IsNullOrWhiteSpace(modelText) ? modelText : missing + modelText,
            rounds,
            notes,
            AnswerOutcome.Answered,
            prepared,
            used,
            check: check);
        yield return Finished(saved, label, tables);
    }

    /// <summary>The reply when the model typed nothing but a table: what was looked up, and that its rows are there.</summary>
    private string WhatWasFound(SourceId source, List<MessageToolCall> used, List<DataTable?> tables, DateOnly askedOn)
    {
        var found = used.Select(toolCall => sources.Show(source, toolCall, askedOn).Lookup?.Text).OfType<string>().ToList();
        return found.Count == 0 ? NothingLookedUp
            : $"{string.Join(". ", found)}.{(tables.Exists(table => table is not null) ? " Rinciannya ada di tabel." : string.Empty)}";
    }

    /// <param name="tables">What the user is shown with each tool call; the rows are not all saved.</param>
    private ReplyFinished Finished(Message saved, string label, List<DataTable?>? tables = null) => new(
        saved, label, saved.ToolCalls is null ? null : [.. saved.ToolCalls.Select((toolCall, index) => sources.Show(saved.AnswerSource, toolCall, Today, tables?[index]))]);

    /// <summary>The user's date.</summary>
    private DateOnly Today => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    /// <summary>
    /// The source the request named, the one the words of the message point at or go on with, or the one the model picks from the question, the
    /// previous reply's source and what the offered sources found for the question.
    /// </summary>
    private async Task<SourceChoice> ChooseSourceAsync(
        PendingReply reply, MessageContext context, ReplyNotes notes, CancellationToken cancellationToken)
    {
        if (reply.RequestedSource is { } requested)
        {
            var named = sources.Find(requested)
                ?? throw new InvalidOperationException($"Answer source '{requested}' was accepted but is not registered.");
            return new SourceChoice(named, AnswerSourceChosenBy.Request, Stats: null, Hint: null, HintFailure: null);
        }

        var message = reply.Conversation.Messages[^1].Content;
        var offered = await sources.OfferedAsync(cancellationToken);
        if ((offered.FirstOrDefault(source => source.IsMeantBy(message) == true) ?? context.StaysWith(offered)) is { } clear)
        {
            return new SourceChoice(clear, AnswerSourceChosenBy.Conversation, Stats: null, Hint: null, HintFailure: null);
        }

        var hints = new Dictionary<SourceId, SourceHint>();
        var begun = notes.Begin();
        foreach (var source in offered)
        {
            if (await source.FindHintAsync(message, context.GoesOnFrom(source, clearly: true), cancellationToken) is { } hint)
            {
                hints.Add(source.Info.Id, hint);
            }
        }

        if (hints.Count > 0)
        {
            notes.Did(AnswerStepKind.Search, begun);
        }

        var lines = hints.Values.Select(hint => hint.PickerLine).OfType<string>().ToList();
        var pick = await notes.DoAsync(
            AnswerStepKind.PickSource,
            () => picker.PickAsync(new PickerQuestion(message, reply.Conversation.PreviousAnswerSource, lines), reply.Model, cancellationToken),
            picked => picked.Stats);
        return new SourceChoice(
            sources.Find(pick.Source)!,
            pick.ChosenBy,
            pick.Stats,
            hints.GetValueOrDefault(pick.Source),
            hints.Values.Select(hint => hint.Failure).FirstOrDefault(failure => failure is not null),
            string.Join(' ', hints.Values.Select(hint => hint.Missing).OfType<string>()));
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
        ModelRounds rounds,
        ReplyNotes notes,
        CancellationToken cancellationToken)
    {
        if (kind is not (MessageKind.FollowUp or MessageKind.Unclear))
        {
            return (context.QuestionFor(kind, source), null);
        }

        var (completed, outcome, problems) = await CompletedAsync(kind, source.Questions!, context.Earlier!.Text, prepared, rounds, notes, cancellationToken);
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
    private static async Task<(string? Question, RewriteOutcome Outcome, IReadOnlyList<RewriteProblemKind> Problems)> CompletedAsync(
        MessageKind kind,
        IQuestionReader questions,
        string earlier,
        ModelReply prepared,
        ModelRounds rounds,
        ReplyNotes notes,
        CancellationToken cancellationToken)
    {
        var message = prepared.Request.Messages[^1].Content;
        var toolbox = prepared.Tools!.Toolbox;
        var ask = FollowUpQuestion.Request(prepared.Request, earlier, message, toolbox.FollowUp);
        if (FollowUpQuestion.Read(await rounds.RewriteAsync(ask, cancellationToken)) is not { } first)
        {
            return (null, RewriteOutcome.None, []);
        }

        var problems = ProblemsOf(first);
        if (problems.Count == 0)
        {
            return (first, RewriteOutcome.Used, []);
        }

        notes.Refused(first, problems);
        var again = FollowUpQuestion.Read(await rounds.RewriteAsync(FollowUpQuestion.Retry(ask, first, problems), cancellationToken));
        var problemsAgain = again is null ? [] : ProblemsOf(again);
        IReadOnlyList<RewriteProblemKind> kinds = [.. problems.Concat(problemsAgain).Select(problem => problem.Kind).Distinct()];
        var onlyMisses = kind == MessageKind.FollowUp && problemsAgain.All(problem => problem.Kind == RewriteProblemKind.LostCondition);
        if (again is not null && (problemsAgain.Count == 0 || onlyMisses))
        {
            return (again, RewriteOutcome.UsedAfterRefusal, kinds);
        }

        if (again is not null)
        {
            notes.Refused(again, problemsAgain);
        }

        return (null, RewriteOutcome.RefusedTwice, kinds);

        IReadOnlyList<RewriteProblem> ProblemsOf(string rewritten)
        {
            var rewrite = new FollowUpRewrite(message, rewritten, earlier, prepared.Tools.Today);
            return [.. toolbox.RewriteProblems(rewrite), .. questions.LostFromEarlier(rewrite)];
        }
    }

    /// <summary>The first round's question without tools, its system prompt replaced by one holding the results.</summary>
    private static ChatRequest AnswerRound(ChatRequest firstRound, ToolUse tools, IReadOnlyList<ChatToolResult> results) =>
        firstRound.Continue(
            [new ChatTurn(ChatRole.System, tools.AnsweringPrompt(results)), .. firstRound.Messages.Skip(1)], // [0] is the system prompt
            tools: null);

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

    /// <summary>Saves the reply with how it was made.</summary>
    private async Task<Message> SaveAnswerAsync(
        PendingReply reply,
        string answer,
        ModelRounds rounds,
        ReplyNotes notes,
        AnswerOutcome outcome,
        PreparedReply prepared,
        IReadOnlyList<MessageToolCall>? toolCalls,
        IReadOnlyList<MessageChoice>? choices = null,
        MessageCheck? check = null)
    {
        if (string.IsNullOrWhiteSpace(answer))
        {
            throw new ChatModelException(ChatModelError.Failed, "The model finished without writing a reply.");
        }

        var message = reply.Conversation.AddAssistantMessage(
            answer,
            reply.Model,
            rounds.Total,
            timeProvider.GetUtcNow(),
            prepared.Sources,
            toolCalls,
            notes.Source,
            CurrentTrace.Id,
            choices,
            check,
            prepared.Conversations,
            prepared.Notes);
        reply.Conversation.TraceLastQuestion(notes.End(outcome));

        // The answer is complete: store it even if the user closed the page in the last millisecond.
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        return message;
    }

    /// <summary>The question was saved before the model was asked; this adds why it has no answer.</summary>
    /// <param name="failure">What ended it; <c>null</c> when the caller stopped reading.</param>
    private async Task SaveWhyUnansweredAsync(PendingReply reply, ReplyNotes notes, Exception? failure, CancellationToken cancellationToken)
    {
        var isStopped = failure is null || (failure is OperationCanceledException && cancellationToken.IsCancellationRequested);
        if (!isStopped)
        {
            notes.Found(AnswerProblem.NoAnswer);
        }

        reply.Conversation.TraceLastQuestion(
            isStopped ? notes.End(AnswerOutcome.Stopped) : notes.End(AnswerOutcome.Failed, ReplyFailure.CodeOf(failure!)));
        try
        {
            // The user may be gone, but why there is no answer is for later.
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            // The caller has to hear why there is no answer, not that this could not be written down.
            traceLog.NotSaved(exception);
        }
    }
}
