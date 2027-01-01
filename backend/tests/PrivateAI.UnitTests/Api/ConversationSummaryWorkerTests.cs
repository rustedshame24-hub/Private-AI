using System.Runtime.CompilerServices;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PrivateAI.API.Chat;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.DeleteConversation;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;
using PrivateAI.UnitTests.Application;
using PrivateAI.UnitTests.Application.EarlierConversations;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Api;

/// <summary>
/// Summarising may never be in the way of a reply, and may not forget a conversation. Runs the real worker, schedule and use
/// case with in-memory fakes.
/// </summary>
public sealed class ConversationSummaryWorkerTests : IDisposable
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);
    private static readonly DateTimeOffset LongAgo = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(promptTokens: 1, completionTokens: 1, duration: TimeSpan.FromSeconds(1));

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly RecordingAccessPolicy _policy = new(allows: true);
    private readonly ListLoggerProvider _logs = new();
    private readonly InMemoryConversationIndex _index = new();

    private static TestUser DefaultOwner => new(DefaultIdentity.User, DefaultIdentity.Tenant);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The first time that is every conversation there is.</summary>
    [Fact]
    public async Task Conversations_an_earlier_run_left_are_summarised_on_start_each_as_its_owner()
    {
        var (first, second) = (TestUser.New(), TestUser.New());
        var (older, newer) = (Conversation(first, "Aku dari Gudang", LongAgo), Conversation(second, "Aku dari Produksi", LongAgo.AddDays(1)));
        using var services = BuildServices(new WritingModel());

        await RunWorkerAsync(services, () => WaitUntilAsync(() => older.Summary is not null && newer.Summary is not null));

        Assert.Equal(
            [(second.UserId, second.TenantId), (first.UserId, first.TenantId)],
            _policy.Asked.Where(asked => asked.UseCase == "SummariseConversationCommand").Select(asked => (asked.User.UserId, asked.User.TenantId)));
    }

    [Fact]
    public async Task A_conversation_waits_until_nobody_has_written_in_it_for_a_while()
    {
        using var services = BuildServices(new WritingModel(), summariseAfter: TimeSpan.FromHours(1));
        var schedule = services.GetRequiredService<ISummaryScheduler>();
        var (recent, old) = (Conversation(TestUser.New(), "Aku dari Gudang", DateTimeOffset.UtcNow), Conversation(TestUser.New(), "Aku dari Produksi", LongAgo));

        await RunWorkerAsync(services, async () =>
        {
            await WaitUntilAsync(() => old.Summary is not null);
            Assert.Null(recent.Summary);

            // Until it is about to outgrow what the model can see.
            schedule.Schedule(UnsummarisedConversation.From(recent), isSoon: true);
            await WaitUntilAsync(() => recent.Summary is not null);
        });
    }

    [Fact]
    public async Task Nothing_is_summarised_while_a_reply_is_being_written()
    {
        var model = new WritingModel();
        var conversation = Conversation(TestUser.New(), "Aku dari Gudang", LongAgo);
        using var services = BuildServices(model);
        var reply = services.GetRequiredService<ChatActivity>().BeginReply();

        await RunWorkerAsync(services, async () =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(300), Ct);
            Assert.Equal(0, model.Asked);

            reply.Dispose();
            await WaitUntilAsync(() => conversation.Summary is not null);
        });
    }

    /// <summary>The model server writes one thing after the other, so the user would wait for the summary.</summary>
    [Fact]
    public async Task Summarising_stops_when_a_reply_begins_and_is_done_again_after_it()
    {
        var model = new WritingModel { NeverEnds = true };
        var conversation = Conversation(TestUser.New(), "Aku dari Gudang", LongAgo);
        using var services = BuildServices(model);
        var activity = services.GetRequiredService<ChatActivity>();

        await RunWorkerAsync(services, async () =>
        {
            await WaitUntilAsync(() => model.Asked == 1);
            model.NeverEnds = false;
            using (activity.BeginReply())
            {
                await WaitUntilAsync(() => model.Interrupted == 1);
                Assert.Null(conversation.Summary);
            }

            await WaitUntilAsync(() => conversation.Summary is not null);
        });

        Assert.Equal(2, model.Asked);
    }

    [Fact]
    public async Task A_model_that_fails_is_asked_again_later()
    {
        var model = new WritingModel { Failure = new ChatModelException(ChatModelError.Unavailable, "Ollama is not reachable.") };
        var conversation = Conversation(TestUser.New(), "Aku dari Gudang", LongAgo);
        using var services = BuildServices(model);

        await RunWorkerAsync(services, async () =>
        {
            await WaitUntilAsync(() => model.Asked >= 1);
            model.Failure = null;
            await WaitUntilAsync(() => conversation.Summary is not null);
        });

        Assert.Contains(_logs.Lines, line => line.Contains("Ollama is not reachable.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_summary_refused_twice_is_not_asked_for_again_and_nobody_reads_why_in_the_log()
    {
        var model = new WritingModel { Writes = "- Anggaran 77 juta" };
        var refused = Conversation(TestUser.New(), "Anggaranku 20 juta", LongAgo.AddDays(1));
        var next = Conversation(TestUser.New(), "Anggaranku 77 juta", LongAgo);
        using var services = BuildServices(model);

        await RunWorkerAsync(services, async () =>
        {
            await WaitUntilAsync(() => next.Summary is not null);
            await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
        });

        Assert.Null(refused.Summary);
        Assert.Equal(3, model.Asked); // twice for the refused one, once for the next
        Assert.Contains(_logs.Lines, line => line.Contains(nameof(SummaryProblemKind.MadeUpNumber), StringComparison.Ordinal));
        Assert.DoesNotContain(_logs.Lines, line => line.Contains("77 juta", StringComparison.Ordinal) || line.Contains("Anggaran", StringComparison.Ordinal));
    }

    [Fact]
    public async Task New_messages_are_summarised_even_when_what_was_left_cannot_be_looked_up()
    {
        _conversations.ListFailure = new InvalidOperationException("Database is down.");
        using var services = BuildServices(new WritingModel());
        var conversation = Conversation(TestUser.New(), "Aku dari Gudang", LongAgo);

        await RunWorkerAsync(services, async () =>
        {
            services.GetRequiredService<ISummaryScheduler>().Schedule(UnsummarisedConversation.From(conversation), isSoon: false);
            await WaitUntilAsync(() => conversation.Summary is not null);
        });
    }

    // --- Finding them again ---

    [Fact]
    public async Task A_summarised_conversation_can_be_found_by_its_owner()
    {
        var owner = TestUser.New();
        var conversation = Conversation(owner, "Aku dari Gudang", LongAgo);
        using var services = BuildServices(new WritingModel());

        await RunWorkerAsync(services, () => WaitUntilAsync(() => Indexed(conversation)?.Version == "2/2"));

        Assert.Equal((owner.UserId, owner.TenantId), (Indexed(conversation)!.OwnerId, Indexed(conversation)!.TenantId));
    }

    /// <summary>Its questions are still worth finding.</summary>
    [Fact]
    public async Task A_conversation_whose_summary_is_refused_can_be_found_too()
    {
        var conversation = Conversation(TestUser.New(), "Anggaranku 20 juta", LongAgo);
        using var services = BuildServices(new WritingModel { Writes = "- Anggaran 77 juta" });

        await RunWorkerAsync(services, () => WaitUntilAsync(() => Indexed(conversation)?.Version == "2/0"));
    }

    /// <summary>Such as after the index was lost, or the embedding model was changed.</summary>
    [Fact]
    public async Task What_is_summarised_but_not_in_the_index_is_indexed_on_start()
    {
        var model = new WritingModel();
        var conversation = Conversation(TestUser.New(), "Aku dari Gudang", LongAgo);
        conversation.SummariseFirst(2, "- Dari Gudang", [], ChatModel, LongAgo);
        using var services = BuildServices(model);

        await RunWorkerAsync(services, () => WaitUntilAsync(() => Indexed(conversation) is not null));

        Assert.Equal(0, model.Asked);
    }

    [Fact]
    public async Task A_deleted_conversation_leaves_the_index()
    {
        var conversation = Conversation(DefaultOwner, "Aku dari Gudang", LongAgo);
        using var services = BuildServices(new WritingModel());

        await RunWorkerAsync(services, async () =>
        {
            await WaitUntilAsync(() => Indexed(conversation) is not null);
            await using (var scope = services.CreateAsyncScope())
            {
                Assert.True(await scope.ServiceProvider.GetRequiredService<ISender>().Send(new DeleteConversationCommand(conversation.Id), Ct));
            }

            await WaitUntilAsync(() => Indexed(conversation) is null);
        });
    }

    /// <summary>Qdrant may start later than the API, and a long conversation needs its summary either way.</summary>
    [Fact]
    public async Task An_index_that_is_down_does_not_stop_the_summaries_and_is_tried_again()
    {
        _index.Failure = new SearchIndexException("Qdrant is not reachable.");
        var (first, second) = (Conversation(TestUser.New(), "Aku dari Gudang", LongAgo), Conversation(TestUser.New(), "Aku dari Produksi", LongAgo));
        using var services = BuildServices(new WritingModel());

        await RunWorkerAsync(services, async () =>
        {
            await WaitUntilAsync(() => first.Summary is not null && second.Summary is not null);
            _index.Failure = null;
            await WaitUntilAsync(() => Indexed(first) is not null && Indexed(second) is not null);
        });

        Assert.Contains(_logs.Lines, line => line.Contains("Qdrant is not reachable.", StringComparison.Ordinal));
    }

    public void Dispose() => _logs.Dispose();

    // --- The plan ---

    [Fact]
    public async Task A_conversation_planned_twice_is_due_once_at_the_later_time_it_was_planned_for()
    {
        var clock = new FixedTimeProvider(LongAgo);
        var schedule = new SummarySchedule(new ChatOptions { SummariseAfter = TimeSpan.FromMinutes(10) }, clock);
        var conversation = new UnsummarisedConversation(Guid.NewGuid(), DefaultIdentity.User, DefaultIdentity.Tenant, LongAgo);
        var later = conversation with { LastMessageAt = LongAgo.AddMinutes(5) };
        schedule.Schedule(conversation, isSoon: false);
        schedule.Schedule(later, isSoon: false);
        schedule.PutBack(conversation, TimeSpan.Zero); // what was planned with a newer message stays

        clock.Now = LongAgo.AddMinutes(11);
        using var notYet = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => schedule.NextAsync(notYet.Token));

        clock.Now = LongAgo.AddMinutes(15);
        Assert.Equal(later, await schedule.NextAsync(Ct));
        using var empty = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => schedule.NextAsync(empty.Token));
    }

    /// <summary>The first start after an upgrade may have thousands of old ones to go.</summary>
    [Fact]
    public async Task A_conversation_about_to_outgrow_goes_before_the_old_ones()
    {
        var clock = new FixedTimeProvider(LongAgo.AddDays(30));
        var schedule = new SummarySchedule(new ChatOptions(), clock);
        var old = new UnsummarisedConversation(Guid.NewGuid(), DefaultIdentity.User, DefaultIdentity.Tenant, LongAgo);
        var outgrowing = old with { Id = Guid.NewGuid(), LastMessageAt = clock.Now };
        schedule.Schedule(old, isSoon: false);
        schedule.Schedule(outgrowing, isSoon: true);
        clock.Now = clock.Now.AddSeconds(2);

        Assert.Equal([outgrowing, old], [await schedule.NextAsync(Ct), await schedule.NextAsync(Ct)]);
    }

    private Conversation Conversation(TestUser owner, string message, DateTimeOffset at)
    {
        var conversation = PrivateAI.Chat.Domain.Conversation.Start(owner.UserId, owner.TenantId, message, at);
        conversation.AddAssistantMessage("Baik.", ChatModel, Stats, at, answerSource: BuiltInSources.Chat);
        _conversations.Seed(conversation);
        return conversation;
    }

    private IndexedConversation? Indexed(Conversation conversation) =>
        _index.Indexed.TryGetValue(conversation.Id, out var found) ? found.Conversation : null;

    /// <summary>The same registrations as the API, with in-memory adapters.</summary>
    private ServiceProvider BuildServices(IChatModel model, TimeSpan? summariseAfter = null) =>
        new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(_logs))
            .AddUseCasePipeline()
            .AddSingleton<IConversationRepository>(_conversations)
            .AddSingleton<IChatUnitOfWork>(_conversations)
            .AddSingleton<IConversationReadOnlyRepository>(_conversations)
            .AddSingleton(model)
            .AddSingleton(new AnswerSources([new ChatSource()], AnswerSourceSettings.Standard))
            .AddSingleton(new ChatOptions
            {
                DefaultModel = ChatModel,
                AllowedModels = [ChatModel],
                SystemPrompt = "Kamu asisten.",
                SummariseAfter = summariseAfter ?? TimeSpan.Zero,
            })
            .AddSingleton<ChatActivity>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<SummarySchedule>()
            .AddSingleton<ISummaryScheduler>(provider => provider.GetRequiredService<SummarySchedule>())
            .AddSingleton<ConversationSummaryWorker>()
            .AddSingleton<IAccessPolicy>(_policy)
            .AddSingleton<IConversationIndex>(_index)
            .AddSingleton<ITextEmbedder>(new KeywordEmbedder())
            .BuildServiceProvider(validateScopes: true);

    /// <summary>Starts the worker, runs <paramref name="whileRunning"/>, then stops it like the API shutting down.</summary>
    private static async Task RunWorkerAsync(ServiceProvider services, Func<Task> whileRunning)
    {
        var worker = services.GetRequiredService<ConversationSummaryWorker>();
        await worker.StartAsync(Ct);
        try
        {
            await whileRunning();
        }
        finally
        {
            await worker.StopAsync(Ct);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTimeOffset.UtcNow + WaitLimit;
        while (!condition())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The worker did not get there in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(20), Ct);
        }
    }

    /// <summary>Writes the same summary every time, unless it is told to fail or to go on until it is cancelled.</summary>
    private sealed class WritingModel : IChatModel
    {
        private int _asked;
        private int _interrupted;

        public string Writes { get; init; } = "- Dari bagian lain";

        public volatile bool NeverEnds;

        public Exception? Failure { get; set; }

        public int Asked => Volatile.Read(ref _asked);

        public int Interrupted => Volatile.Read(ref _interrupted);

        public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var neverEnds = NeverEnds;
            var failure = Failure;
            Interlocked.Increment(ref _asked);
            if (failure is not null)
            {
                throw failure;
            }

            if (neverEnds)
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                finally
                {
                    Interlocked.Increment(ref _interrupted);
                }
            }

            yield return new ChatTextDelta(Writes);
            yield return new ChatCompleted(Stats);
        }
    }

    private sealed class ListLoggerProvider : ILoggerProvider, ILogger
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return [.. _lines];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_lines)
            {
                _lines.Add($"{formatter(state, exception)} {exception}");
            }
        }

        public void Dispose()
        {
        }
    }
}
