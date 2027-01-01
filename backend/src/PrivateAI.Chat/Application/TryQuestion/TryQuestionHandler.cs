using Mediator;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Chat.Application.TryQuestion;

/// <summary>
/// Has the question answered the way a user's is, with the same picker, instructions and tools, so what is found here
/// holds for the chat.
/// </summary>
public sealed class TryQuestionHandler(ISender sender, ICurrentUser user, ChatOptions options, TimeProvider timeProvider)
    : IQueryHandler<TryQuestionQuery, TriedQuestion>
{
    /// <exception cref="ChatModelException">The model failed.</exception>
    public async ValueTask<TriedQuestion> Handle(TryQuestionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // Never added to the repository, so the unit of work does not know it and saves nothing of it.
        var conversation = Conversation.Start(user.UserId, user.TenantId, query.Question, timeProvider.GetUtcNow());
        var reply = new PendingReply(conversation, options.DefaultModel, requestedSource: null, isTried: true);

        ReplySourceChosen? chosen = null;
        var toolCalls = new List<MessageToolCall>();
        var leftOut = new List<string>();
        await foreach (var update in sender.CreateStream(new WriteReplyCommand(reply), cancellationToken))
        {
            if (update is ReplySourceChosen source)
            {
                chosen = source;
            }
            else if (update is ReplyToolCalled called)
            {
                toolCalls.Add(called.ToolCall);
                leftOut.AddRange(called.LeftOut);
            }
            else if (update is ReplyText && toolCalls.Count > 0)
            {
                break; // Every tool has run; the rest is only the answer's text.
            }
        }

        return new TriedQuestion(chosen!.Source, chosen.Label, toolCalls, [.. leftOut.Distinct()], chosen.HintFailure);
    }
}
