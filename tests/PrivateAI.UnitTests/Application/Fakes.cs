using PrivateAI.Application.Chat;
using PrivateAI.Application.Conversations;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// A model that plays scripted answers, or fails, and remembers every request. With <see cref="Rounds"/> each
/// request plays the next round (for example a tool call, then the answer); the last round repeats.
/// </summary>
internal sealed class ScriptedChatModel : IChatModel
{
    private readonly Queue<IReadOnlyList<ChatStreamUpdate>> _rounds;
    private readonly Exception? _failure;

    private ScriptedChatModel(IEnumerable<IReadOnlyList<ChatStreamUpdate>> rounds, Exception? failure)
    {
        _rounds = new Queue<IReadOnlyList<ChatStreamUpdate>>(rounds);
        _failure = failure;
    }

    public List<ChatRequest> Requests { get; } = [];

    public ChatRequest? LastRequest => Requests.Count == 0 ? null : Requests[^1];

    public static ScriptedChatModel Replying(GenerationStats stats, params string[] pieces) =>
        new([[.. pieces.Select(piece => new ChatTextDelta(piece)), new ChatCompleted(stats)]], null);

    public static ScriptedChatModel Failing(Exception failure) => new([[]], failure);

    public static ScriptedChatModel Rounds(params IReadOnlyList<ChatStreamUpdate>[] rounds) => new(rounds, null);

    public IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return PlayAsync(_rounds.Count > 1 ? _rounds.Dequeue() : _rounds.Peek());
    }

    private async IAsyncEnumerable<ChatStreamUpdate> PlayAsync(IReadOnlyList<ChatStreamUpdate> round)
    {
        await Task.Yield();
        foreach (var update in round)
        {
            yield return update;
        }

        if (_failure is not null)
        {
            throw _failure;
        }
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
