using Mediator;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PrivateAI.API;
using PrivateAI.API.Knowledge;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.UnitTests.Application;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Api.Pipeline;

/// <summary>
/// A chat turn sent through the generated mediator with the API's own registrations; only the database, the models and
/// the HR system are fakes. The reply's handler asks the documents through the same mediator, within the same request.
/// </summary>
public sealed class ChatThroughMediatorTests : IDisposable
{
    private const string Question = "berapa gaji K-001?";

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly RecordingLoggerProvider _log = new();
    private readonly ServiceProvider _services;

    public ChatThroughMediatorTests()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Chat:DefaultModel"] = "model",
                ["Chat:AllowedModels:0"] = "model",
                ["Chat:SystemPrompt"] = "Kamu asisten.",
            })
            .Build();
        var documents = new InMemoryKnowledgeDocumentRepository();
        var stats = new GenerationStats(10, 2, TimeSpan.FromSeconds(1));
        _services = new ServiceCollection()
            .AddLogging(logging => logging.SetMinimumLevel(LogLevel.Debug).AddProvider(_log))
            .AddUseCasePipeline()
            .AddChatUseCases(configuration)
            .AddKnowledgeUseCases(configuration)
            .AddSingleton<IConversationRepository>(_conversations)
            .AddSingleton<IChatUnitOfWork>(_conversations)
            .AddSingleton<IConversationReadOnlyRepository>(_conversations)
            .AddSingleton<IKnowledgeDocumentRepository>(documents)
            .AddSingleton<IKnowledgeUnitOfWork>(documents)
            .AddSingleton<IKnowledgeDocumentReadOnlyRepository>(documents)
            .AddSingleton<ITextEmbedder>(new FakeTextEmbedder())
            .AddSingleton<IKnowledgeIndex>(new InMemoryKnowledgeIndex())
            .AddSingleton(AttendanceTools.Empty())
            .AddSingleton(EmployeeTools.Create(new FakeEmployeeFeed(), TimeProvider.System))
            .AddSingleton<IChatModel>(ScriptedChatModel.Rounds(
                [new ChatTextDelta("""{"sumber": "biasa"}"""), new ChatCompleted(stats)],
                [new ChatTextDelta("Hal"), new ChatTextDelta("o!"), new ChatCompleted(stats)]))
            .BuildServiceProvider(validateScopes: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task A_turn_is_answered_saved_and_logged_without_what_was_said()
    {
        await using var request = _services.CreateAsyncScope();
        var sender = request.ServiceProvider.GetRequiredService<ISender>();

        var text = new List<string>();
        await foreach (var update in sender.CreateStream(new WriteReplyCommand(await StartAsync(sender)), Ct))
        {
            if (update is ReplyText piece)
            {
                text.Add(piece.Text);
            }
        }

        Assert.Equal(["Hal", "o!"], text);
        Assert.Equal([Question, "Halo!"], Assert.Single(_conversations.Conversations).Messages.Select(message => message.Content));
        // Plain chat asks twice whether documents are ready: for the picker, and for what else can be asked.
        Assert.Equal(
            [
                "Chat SendChatMessageCommand finished",
                "Knowledge AnyDocumentReadyQuery finished",
                "Knowledge AnyDocumentReadyQuery finished",
                "Chat WriteReplyCommand finished",
            ],
            _log.PipelineLines.Select(line => string.Join(' ', line.Split(' ').Take(3))));
        Assert.DoesNotContain(_log.PipelineLines, line => line.Contains("K-001", StringComparison.Ordinal) || line.Contains("Halo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_reply_abandoned_halfway_does_not_leave_the_chat_busy()
    {
        await using var request = _services.CreateAsyncScope();
        var sender = request.ServiceProvider.GetRequiredService<ISender>();
        var activity = _services.GetRequiredService<ChatActivity>();

        await using (var updates = sender.CreateStream(new WriteReplyCommand(await StartAsync(sender)), Ct).GetAsyncEnumerator(Ct))
        {
            Assert.True(await updates.MoveNextAsync());
            Assert.False(activity.IsIdle);
        }

        Assert.True(activity.IsIdle);
        Assert.StartsWith("Chat WriteReplyCommand left unfinished after", _log.PipelineLines[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refused_input_saves_nothing()
    {
        await using var request = _services.CreateAsyncScope();

        var result = await request.ServiceProvider.GetRequiredService<ISender>()
            .Send(new SendChatMessageCommand(null, Question, "model-lain"), Ct);

        Assert.Equal("model", result.Invalid?.Field);
        Assert.Empty(_conversations.Conversations);
        Assert.Matches(@"^Chat SendChatMessageCommand refused in \d+ ms: invalid model$", Assert.Single(_log.PipelineLines));
    }

    private static async Task<PendingReply> StartAsync(ISender sender)
    {
        var result = await sender.Send(new SendChatMessageCommand(null, Question, null), Ct);
        return Assert.IsType<ReplyStarted>(result.Value).Reply;
    }

    /// <summary>Keeps the lines the pipeline logged, in order.</summary>
    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public List<string> PipelineLines { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, PipelineLines);

        public void Dispose()
        {
        }

        private sealed class Logger(string category, List<string> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (category.StartsWith("PrivateAI.API.Pipeline.", StringComparison.Ordinal))
                {
                    lines.Add(formatter(state, exception));
                }
            }
        }
    }
}
