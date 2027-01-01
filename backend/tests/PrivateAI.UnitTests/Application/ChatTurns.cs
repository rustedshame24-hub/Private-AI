using Mediator;
using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Summaries;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// Chat turns as the API runs them: <see cref="SendChatMessageCommand"/> with its input check, then
/// <see cref="WriteReplyCommand"/>, each with the real handler and the pipeline's behaviors around it.
/// </summary>
internal sealed class ChatTurns(
    InMemoryConversationRepository conversations,
    IChatModel chatModel,
    ChatActivity chatActivity,
    ISender knowledge,
    RestToolbox attendanceTools,
    RestToolbox employeeTools,
    ChatOptions options,
    TimeProvider timeProvider,
    params IAnswerSource[] connectors)
{
    public static readonly AnswerVersions Versions = new("prompts-1", "7", "folder-1", "commit-1");

    public RecordingToolRunLog ToolRuns { get; } = new();

    public RecordingRewriteLog Rewrites { get; } = new();

    public RecordingAnswerTraceLog UnsavedTraces { get; } = new();

    public RecordingSummaryScheduler Summaries { get; } = new();

    /// <summary>What the user wants to be remembered; nothing unless a test says so.</summary>
    public IRememberedNotes Notes { get; init; } = new NoNotes();

    // One per turn, like the request scope of the API.
    private readonly AnswerSources _sources = new(
    [
        new ChatSource(), new DocumentsSource(knowledge, options), AttendanceFile.Source(attendanceTools), EmployeesFile.Source(employeeTools),
        .. connectors,
    ],
        AnswerSourceSettings.Standard);

    public async Task<ChatTurn> StartAsync(SendChatMessageCommand command, CancellationToken cancellationToken)
    {
        var handler = new SendChatMessageHandler(conversations, conversations, Summaries, TestUser.BuiltIn, options, timeProvider);
        var check = new ValidationBehavior<SendChatMessageCommand, Validated<StartReplyOutcome>>(
            new SendChatMessageValidator(options, _sources));
        return new ChatTurn(await check.Handle(command, handler.Handle, cancellationToken), StreamAsync);
    }

    public IAsyncEnumerable<ReplyUpdate> StreamAsync(PendingReply reply, CancellationToken cancellationToken)
    {
        var handler = new WriteReplyHandler(
            conversations,
            chatModel,
            chatActivity,
            _sources,
            new ReplyRequests(_sources, Notes, options, timeProvider),
            new AnswerSourcePicker(chatModel, options, _sources),
            new ToolRunner([ToolRuns], timeProvider),
            Rewrites,
            UnsavedTraces,
            Versions,
            timeProvider);
        var log = new LoggingStreamBehavior<WriteReplyCommand, ReplyUpdate>(
            NullLogger<LoggingStreamBehavior<WriteReplyCommand, ReplyUpdate>>.Instance);
        return log.Handle(new WriteReplyCommand(reply), handler.Handle, cancellationToken);
    }

    /// <summary>How the first message of a turn ended, and the reply that can be streamed from there.</summary>
    internal sealed class ChatTurn(
        Validated<StartReplyOutcome> result, Func<PendingReply, CancellationToken, IAsyncEnumerable<ReplyUpdate>> stream)
    {
        /// <summary>The input that was refused; fails the test when it was accepted.</summary>
        public InvalidInput Refused => Assert.IsType<InvalidInput>(result.Invalid);

        /// <summary>The outcome; fails the test when the input was refused.</summary>
        public StartReplyOutcome Outcome => result.Value;

        /// <summary>The reply waiting to be written; fails the test when there is none.</summary>
        public ChatReply Reply => new(Assert.IsType<ReplyStarted>(result.Value).Reply, stream);
    }

    /// <summary>A reply waiting to be written.</summary>
    internal sealed class ChatReply(PendingReply pending, Func<PendingReply, CancellationToken, IAsyncEnumerable<ReplyUpdate>> stream)
    {
        public Guid ConversationId => pending.ConversationId;

        public IAsyncEnumerable<ReplyUpdate> StreamAsync(CancellationToken cancellationToken) => stream(pending, cancellationToken);
    }
}
