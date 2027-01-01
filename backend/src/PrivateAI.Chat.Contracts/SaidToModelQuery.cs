using Mediator;

namespace PrivateAI.Chat.Contracts;

/// <summary>
/// What did the user say that the model answered by itself? <c>null</c> when a system, a document or the application answered, when
/// the conversation has gone on since, or when the current user has no such reply.
/// </summary>
public sealed record SaidToModelQuery(Guid ConversationId, Guid ReplyId) : IQuery<SaidToModel?>;

/// <param name="Text">As they typed it.</param>
/// <param name="Model">The model that answered, which is most likely still loaded.</param>
public sealed record SaidToModel(string Text, string Model);
