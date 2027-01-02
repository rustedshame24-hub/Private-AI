using Mediator;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Chat.Application.AskQuestion;

/// <summary>
/// Has a question answered the way a user's is, and the one before it first, so that the conversation it goes on from is a real
/// one. The conversation is never added to the repository, so the unit of work does not know it and saves nothing of it.
/// </summary>
public sealed class AskQuestionHandler(ISender sender, ICurrentUser user, ChatOptions options, TimeProvider timeProvider)
    : IQueryHandler<AskQuestionQuery, AnswerGiven>
{
    public async ValueTask<AnswerGiven> Handle(AskQuestionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        IReadOnlyList<ShownToolCall> shown = [];
        var conversation = Conversation.Start(user.UserId, user.TenantId, query.Before ?? query.Question, timeProvider.GetUtcNow());
        try
        {
            shown = await AnswerAsync(conversation, cancellationToken);
            if (query.Before is not null)
            {
                conversation.AddUserMessage(query.Question, timeProvider.GetUtcNow());
                shown = []; // what the first one showed does not count when this one fails
                shown = await AnswerAsync(conversation, cancellationToken);
            }
        }
        catch (Exception exception) when (ReplyFailure.ExpectedCodeOf(exception) is not null)
        {
            // The trace has it. Anything else is a bug, and goes to the caller.
        }

        var reply = conversation.Messages[^1] is { Role: MessageRole.Assistant } last ? last : null;
        var trace = conversation.Messages.Last(message => message.Role == MessageRole.User).Trace!;
        var tables = shown.Select(toolCall => toolCall.Table?.Written()).OfType<string>().ToList();
        return new AnswerGiven(EndingOf(trace), reply?.Content, trace.Source?.Value, trace.Failure) { Rows = tables.Count == 0 ? null : string.Join('\n', tables) };
    }

    /// <returns>What was looked up for it, as the user would be shown it.</returns>
    private async Task<IReadOnlyList<ShownToolCall>> AnswerAsync(Conversation conversation, CancellationToken cancellationToken)
    {
        var reply = new PendingReply(conversation, options.DefaultModel, requestedSource: null, isTried: true);
        IReadOnlyList<ShownToolCall> shown = [];
        await foreach (var update in sender.CreateStream(new WriteReplyCommand(reply), cancellationToken))
        {
            // The text is read from the conversation when it is complete.
            shown = update is ReplyFinished { ToolCalls: { } toolCalls } ? toolCalls : shown;
        }

        return shown;
    }

    private static AnswerEnding EndingOf(AnswerTrace trace) => trace.Outcome switch
    {
        // Also when the model wrote something below "no document has M-77".
        AnswerOutcome.Answered when trace.Problems.Contains(AnswerProblem.NotFound) => AnswerEnding.NotFound,
        AnswerOutcome.Answered => AnswerEnding.Answered,
        AnswerOutcome.NotFound => AnswerEnding.NotFound,
        AnswerOutcome.AskedBack => AnswerEnding.AskedBack,
        AnswerOutcome.Failed => AnswerEnding.Failed,
        _ => throw new InvalidOperationException($"A question that was not stopped ended as {trace.Outcome}."),
    };
}
