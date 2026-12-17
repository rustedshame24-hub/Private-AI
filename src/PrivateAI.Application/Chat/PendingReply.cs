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

    internal PendingReply(
        Conversation conversation,
        ChatRequest request,
        IChatModel chatModel,
        IConversationRepository repository,
        ChatActivity chatActivity,
        TimeProvider timeProvider,
        IReadOnlyList<MessageSource>? sources = null)
    {
        _conversation = conversation;
        _request = request;
        _chatModel = chatModel;
        _repository = repository;
        _chatActivity = chatActivity;
        _timeProvider = timeProvider;
        UserMessageId = conversation.Messages[^1].Id;
        Sources = sources;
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
    /// <exception cref="ChatModelException">The model failed; the question stays saved without an answer.</exception>
    /// <exception cref="ConversationConflictException">Another request added a message to this conversation meanwhile.</exception>
    public async IAsyncEnumerable<ReplyUpdate> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var text = new StringBuilder();

        // Disposed however the stream ends: finished, failed, or abandoned by the caller.
        using var busy = _chatActivity.BeginReply();
        await foreach (var update in _chatModel.StreamReplyAsync(_request, cancellationToken))
        {
            switch (update)
            {
                case ChatTextDelta delta:
                    text.Append(delta.Text);
                    yield return new ReplyText(delta.Text);
                    break;

                case ChatCompleted completed:
                    yield return new ReplyFinished(await SaveAnswerAsync(text.ToString(), completed.Stats));
                    yield break;
            }
        }
    }

    private async Task<Message> SaveAnswerAsync(string answer, GenerationStats stats)
    {
        if (string.IsNullOrWhiteSpace(answer))
        {
            throw new ChatModelException(ChatModelError.Failed, "The model finished without writing a reply.");
        }

        var message = _conversation.AddAssistantMessage(answer, _request.Model, stats, _timeProvider.GetUtcNow(), Sources);

        // The answer is complete: store it even if the user closed the page in the last millisecond.
        await _repository.SaveChangesAsync(CancellationToken.None);
        return message;
    }
}
