using Mediator;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>
/// Write the answer to a saved question: streamed piece by piece as <see cref="ReplyUpdate"/>, then saved. Send it in
/// the same request as the <c>SendChatMessageCommand</c> that saved the question.
/// </summary>
/// <param name="Reply">The saved question, its model and the answer source the request named.</param>
public sealed record WriteReplyCommand(PendingReply Reply) : IStreamCommand<ReplyUpdate>;
