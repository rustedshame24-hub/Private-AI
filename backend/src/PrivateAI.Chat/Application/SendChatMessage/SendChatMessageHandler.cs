using Mediator;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.SendChatMessage;

/// <summary>
/// Use case "the user sends a chat message": save the question, so it survives even when the model fails. The answer is
/// written by the next message, <c>WriteReplyCommand</c>. A summary of the conversation is planned, for when nobody writes in it any
/// more, or for right after the answer when it is about to outgrow what the model can see. The input is already checked by
/// <see cref="SendChatMessageValidator"/>.
/// </summary>
public sealed class SendChatMessageHandler(
    IConversationRepository repository,
    IChatUnitOfWork unitOfWork,
    ISummaryScheduler summaries,
    ICurrentUser user,
    ChatOptions options,
    TimeProvider timeProvider) : ICommandHandler<SendChatMessageCommand, Validated<StartReplyOutcome>>
{
    public async ValueTask<Validated<StartReplyOutcome>> Handle(SendChatMessageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Validated.Accept(await SaveQuestionAsync(command, cancellationToken));
    }

    private async Task<StartReplyOutcome> SaveQuestionAsync(SendChatMessageCommand command, CancellationToken cancellationToken)
    {
        Conversation? existing = null;
        if (command.ConversationId is { } conversationId)
        {
            existing = await repository.GetAsync(conversationId, cancellationToken);
            if (existing is null)
            {
                return new ConversationNotFound(conversationId);
            }
        }

        var now = timeProvider.GetUtcNow();
        var conversation = existing ?? Conversation.Start(user.UserId, user.TenantId, command.Message!, now);
        if (existing is null)
        {
            repository.Add(conversation);
        }
        else
        {
            conversation.AddUserMessage(command.Message!, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        summaries.Schedule(UnsummarisedConversation.From(conversation), isSoon: HistoryOutgrows.Soon(conversation, options));

        var model = string.IsNullOrWhiteSpace(command.Model) ? options.DefaultModel : command.Model;
        return new ReplyStarted(new PendingReply(conversation, model, RequestedSource(command)));
    }

    /// <summary>The source a checked message names; <c>null</c> to let the model choose.</summary>
    private static SourceId? RequestedSource(SendChatMessageCommand command) =>
        command.Source is null or SourceId.Auto ? null : new SourceId(command.Source);
}
