using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Snapshots;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Snapshots;
using PrivateAI.UnitTests.Application.Connectors.Rest;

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

/// <summary>
/// Both repositories and the unit of work on one dictionary. Counts saves so tests can check when data was written.
/// </summary>
internal sealed class InMemoryConversationRepository : IConversationRepository, IConversationReadOnlyRepository, IChatUnitOfWork
{
    private readonly Dictionary<Guid, Conversation> _saved = [];
    private readonly List<Conversation> _added = [];

    public int SaveCount { get; private set; }

    /// <summary>Thrown by every save when set, as a database that is down would.</summary>
    public Exception? SaveFailure { get; set; }

    public CancellationToken LastSaveToken { get; private set; }

    public IReadOnlyCollection<Conversation> Conversations => _saved.Values;

    public void Seed(Conversation conversation) => _saved[conversation.Id] = conversation;

    public Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_saved.GetValueOrDefault(id));

    /// <summary>The limit the list was last read with; whose conversations are in it is tested on PostgreSQL.</summary>
    public int? LastListLimit { get; private set; }

    public Task<IReadOnlyList<ConversationSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        LastListLimit = limit;
        return Task.FromResult<IReadOnlyList<ConversationSummary>>(
        [
            .. _saved.Values
                .OrderByDescending(conversation => conversation.UpdatedAt)
                .Take(limit)
                .Select(conversation => new ConversationSummary(conversation.Id, conversation.Title, conversation.CreatedAt, conversation.UpdatedAt, conversation.Messages.Count)),
        ]);
    }

    /// <summary>Thrown by every look for unsummarised conversations when set.</summary>
    public Exception? ListFailure { get; set; }

    public Task<IReadOnlyList<UnsummarisedConversation>> ListUnsummarisedAsync(CancellationToken cancellationToken) =>
        ListFailure is null
            ? Task.FromResult<IReadOnlyList<UnsummarisedConversation>>(
                [.. _saved.Values.Where(conversation => conversation.NotSummarised > 0).OrderByDescending(conversation => conversation.UpdatedAt).Select(UnsummarisedConversation.From)])
            : Task.FromException<IReadOnlyList<UnsummarisedConversation>>(ListFailure);

    public Task<IReadOnlyList<SavedConversationVersion>> ListVersionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SavedConversationVersion>>([.. _saved.Values.Select(SavedConversationVersion.Of)]);

    public Task<IReadOnlyDictionary<Guid, string>> GetTitlesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(_saved.Values.Where(conversation => ids.Contains(conversation.Id)).ToDictionary(conversation => conversation.Id, conversation => conversation.Title));

    public void Add(Conversation conversation) => _added.Add(conversation);

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_saved.Remove(id));

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            return Task.FromException(SaveFailure);
        }

        LastSaveToken = cancellationToken;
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

    /// <summary>The zone of the user; that of this computer unless a test needs another.</summary>
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

    public override TimeZoneInfo LocalTimeZone => Zone;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>A toolbox with one tool that always finds the same result, and remembers its calls.</summary>
internal sealed class StubToolbox(string toolName, string result) : IChatToolbox
{
    public const string Version = "0123456789abcdef";

    public List<ChatToolCall> Calls { get; } = [];

    /// <summary>What each call was for.</summary>
    public List<AskedQuestion> Questions { get; } = [];

    /// <summary>What the last answer round was given.</summary>
    public IReadOnlyList<ChatToolResult> AnsweredFrom { get; private set; } = [];

    public bool Succeeds { get; init; } = true;

    /// <summary>What it says it really ran with; <c>null</c> for what the model wrote.</summary>
    public IReadOnlyDictionary<string, string>? RanWith { get; init; }

    public IReadOnlyList<string> LeavesOut { get; init; } = [];

    public ToolRunDetails Details { get; init; } = ToolRunDetails.None;

    /// <summary>The rows it finds.</summary>
    public DataTable? Table { get; init; }

    public MessageChart? Chart { get; init; }

    public ToolEffect Effect { get; init; } = ToolEffect.ReadsData;

    public IReadOnlyList<ChatTool> Tools { get; } = [new(toolName, "Looks something up.", [new("barang", "What to look up.", Required: false)])];

    public IReadOnlyList<CatalogTool> Catalog => [new(Tools[0], Effect, Version)];

    public int ReservedTokens => 50;

    public string Instructions(DateOnly today) => $"Use {toolName} to answer.";

    public string AnswerInstructions(DateOnly today, IReadOnlyList<ChatToolResult> results)
    {
        AnsweredFrom = results;
        return $"Answer from: {string.Join(" | ", results.Select(found => found.Content))}";
    }

    public ChatToolCall? HelpCall(string message) => null;

    public FollowUpGuide FollowUp { get; init; } = new("the weather", "weather");

    /// <summary>What it finds wrong with a rewrite, by the rewrite's text; nothing with any other.</summary>
    public Dictionary<string, string[]> Refuses { get; } = [];

    /// <summary>Every rewrite it was asked about.</summary>
    public List<FollowUpRewrite> Rewrites { get; } = [];

    public IReadOnlyList<RewriteProblem> RewriteProblems(FollowUpRewrite rewrite)
    {
        Rewrites.Add(rewrite);
        return [.. Refuses.GetValueOrDefault(rewrite.Rewritten, []).Select(clause => new RewriteProblem(RewriteProblemKind.LostWords, clause))];
    }

    /// <summary>The calls of earlier replies it ran again, each with the day it was asked on.</summary>
    public List<(ChatToolCall Call, DateOnly AskedOn)> Again { get; } = [];

    public Task<ChatToolResult> RunAgainAsync(ChatToolCall toolCall, DateOnly askedOn, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Again.Add((toolCall, askedOn));
        return Found();
    }

    public Task<ChatToolResult> RunAsync(ChatToolCall toolCall, AskedQuestion question, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add(toolCall);
        Questions.Add(question);
        return Found();
    }

    private Task<ChatToolResult> Found() => Task.FromResult(new ChatToolResult(result, Succeeds, Table?.TotalRows ?? 1, Chart)
    {
        Arguments = RanWith, LeftOut = LeavesOut, Details = Details, Table = Table,
    });
}

/// <summary>A remote system with tools the test sets, which answers with <see cref="Result"/> or fails with <see cref="Failure"/>.</summary>
internal sealed class FakeToolServer : IRemoteToolServer
{
    public List<RemoteTool> Tools { get; init; } = [];

    public RemoteToolResult Result { get; set; } = new("{\"rows\":[]}", null, IsError: false);

    /// <summary>Thrown by every call when set, as a system that cannot be reached would.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Thrown by tool calls only: the system still lists its tools.</summary>
    public Exception? CallFailure { get; set; }

    /// <summary>What a call waits for before it answers or fails; at once when <c>null</c>.</summary>
    public Task? CallsWaitFor { get; set; }

    public List<(string Name, IReadOnlyDictionary<string, object?> Arguments)> Calls { get; } = [];

    public int ListCount { get; private set; }

    public bool Disposed { get; private set; }

    public Task<IReadOnlyList<RemoteTool>> ListToolsAsync(CancellationToken cancellationToken)
    {
        ListCount++;
        return Failure is null ? Task.FromResult<IReadOnlyList<RemoteTool>>(Tools) : Task.FromException<IReadOnlyList<RemoteTool>>(Failure);
    }

    public async Task<RemoteToolResult> CallAsync(string name, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        Calls.Add((name, arguments));
        await (CallsWaitFor ?? Task.CompletedTask);
        return (Failure ?? CallFailure) is { } failure ? throw failure : Result;
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

/// <summary>Hands out the servers a test prepared, one per connection, and counts the connections.</summary>
internal sealed class FakeToolServerFactory(params FakeToolServer[] servers) : IRemoteToolServerFactory
{
    private readonly Queue<FakeToolServer> _servers = new(servers);

    public List<FakeToolServer> Created { get; } = [];

    public IRemoteToolServer Create(McpConnectorDefinition definition)
    {
        var server = _servers.Count > 1 ? _servers.Dequeue() : _servers.Peek();
        Created.Add(server);
        return server;
    }
}

/// <summary>The connectors of a test, without a dependency injection container.</summary>
internal static class TestConnectors
{
    /// <summary>Connectors of systems that speak MCP.</summary>
    public static ConnectorRegistry Registry(
        IReadOnlyList<ConnectorDefinition> definitions, FakeToolServerFactory servers, TimeProvider clock, RecordingConnectorCallLog? calls = null) =>
        new(definitions, servers, new FakeRowFeed(), DailyCopies(clock), calls ?? new RecordingConnectorCallLog(), clock);

    /// <summary>Connectors of systems with a REST API.</summary>
    public static ConnectorRegistry Registry(IReadOnlyList<ConnectorDefinition> definitions, FakeRowFeed rows, TimeProvider clock) =>
        new(definitions, new FakeToolServerFactory(new FakeToolServer()), rows, DailyCopies(clock), new RecordingConnectorCallLog(), clock);

    public static SnapshotCache DailyCopies(TimeProvider clock) => new(new InMemorySnapshotStore(), new SnapshotOptions(), clock);

    /// <summary>The tools while no other source can be asked, which only matters to what is said about the others.</summary>
    public static Task<IChatToolbox?> ToolboxAsync(this ConnectorRegistry registry, string connectorId, CancellationToken cancellationToken) =>
        registry.ToolboxAsync(connectorId, [], cancellationToken);
}
