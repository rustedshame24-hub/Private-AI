using PrivateAI.Application.Chat;
using PrivateAI.Application.Conversations;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.UnitTests.Application;

/// <summary>A model that "answers" with scripted pieces, or fails, and remembers what it was asked.</summary>
internal sealed class ScriptedChatModel(
    IReadOnlyList<string> pieces, GenerationStats? stats, Exception? failure) : IChatModel
{
    public ChatRequest? LastRequest { get; private set; }

    public static ScriptedChatModel Replying(GenerationStats stats, params string[] pieces) => new(pieces, stats, null);

    public static ScriptedChatModel Failing(Exception failure) => new([], null, failure);

    public IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return PlayAsync();
    }

    private async IAsyncEnumerable<ChatStreamUpdate> PlayAsync()
    {
        await Task.Yield();
        foreach (var piece in pieces)
        {
            yield return new ChatTextDelta(piece);
        }

        if (failure is not null)
        {
            throw failure;
        }

        yield return new ChatCompleted(stats!);
    }
}

/// <summary>Repository in a dictionary. Counts saves so tests can check when data was written.</summary>
internal sealed class InMemoryConversationRepository : IConversationRepository
{
    private readonly Dictionary<Guid, Conversation> _saved = [];
    private readonly List<Conversation> _added = [];

    public int SaveCount { get; private set; }

    public IReadOnlyCollection<Conversation> Conversations => _saved.Values;

    public void Seed(Conversation conversation) => _saved[conversation.Id] = conversation;

    public Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_saved.GetValueOrDefault(id));

    public Task<IReadOnlyList<ConversationSummary>> ListAsync(int limit, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not used by the use case tests.");

    public void Add(Conversation conversation) => _added.Add(conversation);

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_saved.Remove(id));

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        foreach (var conversation in _added)
        {
            _saved[conversation.Id] = conversation;
        }

        _added.Clear();
        SaveCount++;
        return Task.CompletedTask;
    }
}

/// <summary>A clock the test controls.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
