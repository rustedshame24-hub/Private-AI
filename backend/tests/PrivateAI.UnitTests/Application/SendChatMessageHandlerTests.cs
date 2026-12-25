using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Connectors;
using PrivateAI.Application.Employees;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

public sealed class SendChatMessageHandlerTests
{
    private const string DefaultModel = "llama3.1:8b-instruct-q4_K_M";
    private const string FastModel = "llama3.2:3b-instruct-q4_K_M";
    private const string SystemPrompt = "Kamu asisten.";
    private const string PlainChat = "chat";

    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats ReplyStats = new(promptTokens: 20, completionTokens: 3, duration: TimeSpan.FromSeconds(1));

    private readonly InMemoryConversationRepository _repository = new();
    private readonly FixedTimeProvider _clock = new(T0);
    private readonly ChatActivity _chatActivity = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Happy path ---

    [Fact]
    public async Task New_conversation_saves_the_question_first_then_streams_and_saves_the_reply()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Hal", "o!");

        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", null, Source: PlainChat), Ct);

        var reply = Assert.IsType<ReplyStarted>(outcome).Reply;
        var saved = Assert.Single(_repository.Conversations);
        Assert.Equal(reply.ConversationId, saved.Id);
        Assert.Equal(1, _repository.SaveCount); // the question is stored before the model is asked
        Assert.Single(saved.Messages);

        _clock.Now = T0.AddSeconds(2);
        var updates = await CollectAsync(reply);

        Assert.Equal([new ReplyText("Hal"), new ReplyText("o!")], updates.OfType<ReplyText>());
        var answer = Assert.IsType<ReplyFinished>(updates[^1]).AssistantMessage;
        Assert.Equal("Halo!", answer.Content);
        Assert.Equal(DefaultModel, answer.Model);
        Assert.Equal(ReplyStats, answer.Stats);
        Assert.Equal(T0.AddSeconds(2), answer.CreatedAt);
        Assert.Equal(2, _repository.SaveCount);
        Assert.Equal(2, saved.Messages.Count);
    }

    [Fact]
    public async Task Follow_up_sends_the_system_prompt_and_the_whole_history_to_the_model()
    {
        var conversation = Conversation.Start("Nama saya Budi.", T0);
        conversation.AddAssistantMessage("Halo Budi!", DefaultModel, ReplyStats, T0);
        _repository.Seed(conversation);
        var model = ScriptedChatModel.Replying(ReplyStats, "Budi.");

        var outcome = await CreateHandler(model)
            .StartAsync(new SendChatMessageCommand(conversation.Id, "Siapa nama saya?", null, Source: PlainChat), Ct);
        await CollectAsync(Assert.IsType<ReplyStarted>(outcome).Reply);

        ChatTurn[] expected =
        [
            new(ChatRole.User, "Nama saya Budi."),
            new(ChatRole.Assistant, "Halo Budi!"),
            new(ChatRole.User, "Siapa nama saya?"),
        ];
        var messages = model.LastRequest!.Messages;
        Assert.Equal(ChatRole.System, messages[0].Role);
        // Plain chat also gets what else can be asked (ChatWithAnswerSourcePickerTests).
        Assert.StartsWith(SystemPrompt, messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(expected, messages.Skip(1));
        Assert.Equal(DefaultModel, model.LastRequest.Model);
    }

    [Fact]
    public async Task Chosen_model_is_used_when_it_is_allowed()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Hai");

        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", FastModel, Source: PlainChat), Ct);
        var updates = await CollectAsync(Assert.IsType<ReplyStarted>(outcome).Reply);

        Assert.Equal(FastModel, model.LastRequest!.Model);
        Assert.Equal(FastModel, Assert.IsType<ReplyFinished>(updates[^1]).AssistantMessage.Model);
    }

    // --- Rejected input: nothing saved, model never asked ---

    [Fact]
    public async Task Model_that_is_not_allowed_is_rejected()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Hai");

        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", "gpt-4", Source: PlainChat), Ct);

        var invalid = Assert.IsType<InvalidChatInput>(outcome);
        Assert.Equal("model", invalid.Field);
        Assert.Contains(FastModel, invalid.Error, StringComparison.Ordinal);
        AssertNothingHappened(model);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_message_is_rejected(string? message)
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Hai");

        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, message, null, Source: PlainChat), Ct);

        Assert.Equal("message", Assert.IsType<InvalidChatInput>(outcome).Field);
        AssertNothingHappened(model);
    }

    [Fact]
    public async Task Message_longer_than_the_limit_is_rejected()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Hai");

        var outcome = await CreateHandler(model)
            .StartAsync(new SendChatMessageCommand(null, new string('x', 101), null), Ct);

        var invalid = Assert.IsType<InvalidChatInput>(outcome);
        Assert.Equal("message", invalid.Field);
        Assert.Contains("100", invalid.Error, StringComparison.Ordinal);
        AssertNothingHappened(model);
    }

    [Fact]
    public async Task Unknown_conversation_is_reported_as_not_found()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Hai");
        var unknownId = Guid.CreateVersion7();

        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(unknownId, "Halo", null, Source: PlainChat), Ct);

        Assert.Equal(unknownId, Assert.IsType<ConversationNotFound>(outcome).ConversationId);
        AssertNothingHappened(model);
    }

    // --- Model failures ---

    [Fact]
    public async Task When_the_model_fails_the_question_stays_saved_without_a_reply()
    {
        var model = ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "Ollama is down."));
        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", null, Source: PlainChat), Ct);
        var reply = Assert.IsType<ReplyStarted>(outcome).Reply;

        await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(reply));

        Assert.Single(Assert.Single(_repository.Conversations).Messages);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task Empty_reply_from_the_model_is_reported_as_a_model_failure()
    {
        var model = ScriptedChatModel.Replying(ReplyStats); // completes without writing anything
        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", null, Source: PlainChat), Ct);

        var error = await Assert.ThrowsAsync<ChatModelException>(
            () => CollectAsync(Assert.IsType<ReplyStarted>(outcome).Reply));

        Assert.Equal(ChatModelError.Failed, error.Error);
        Assert.Single(Assert.Single(_repository.Conversations).Messages);
    }

    // --- Helpers ---

    [Fact]
    public async Task Model_is_told_the_context_window_the_history_was_trimmed_for()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Halo!");

        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", null, Source: PlainChat), Ct);
        await CollectAsync(Assert.IsType<ReplyStarted>(outcome).Reply);

        Assert.Equal(4096, model.LastRequest!.ContextWindowTokens);
    }

    [Theory]
    [InlineData(DefaultModel, false)]
    [InlineData(FastModel, null)]
    public async Task Thinking_is_turned_off_for_the_models_the_settings_name(string chosenModel, bool? think)
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Halo!");

        var outcome = await CreateHandler(model, modelsWithThinkingOff: [DefaultModel])
            .StartAsync(new SendChatMessageCommand(null, "Halo", chosenModel, Source: PlainChat), Ct);
        await CollectAsync(Assert.IsType<ReplyStarted>(outcome).Reply);

        Assert.Equal(think, model.LastRequest!.Think);
    }

    [Theory]
    [InlineData(0.2)]
    [InlineData(null)]
    public async Task The_temperature_in_the_settings_is_sent_to_the_model(double? temperature)
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Halo!");

        var outcome = await CreateHandler(model, temperature: temperature)
            .StartAsync(new SendChatMessageCommand(null, "Halo", null, Source: PlainChat), Ct);
        await CollectAsync(Assert.IsType<ReplyStarted>(outcome).Reply);

        Assert.Equal(temperature, model.LastRequest!.Temperature);
    }

    // --- Chat comes first (indexing waits while a reply is written) ---

    [Fact]
    public async Task Chat_counts_as_busy_only_while_the_reply_is_being_written()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Hal", "o!");
        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", null, Source: PlainChat), Ct);
        var reply = Assert.IsType<ReplyStarted>(outcome).Reply;
        Assert.True(_chatActivity.IsIdle);

        await using (var updates = reply.StreamAsync(Ct).GetAsyncEnumerator(Ct))
        {
            Assert.True(await updates.MoveNextAsync());
            Assert.False(_chatActivity.IsIdle);
            while (await updates.MoveNextAsync())
            {
            }
        }

        Assert.True(_chatActivity.IsIdle);
    }

    [Fact]
    public async Task A_failed_reply_does_not_leave_the_chat_busy()
    {
        var model = ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "Ollama is down."));
        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", null, Source: PlainChat), Ct);

        await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(Assert.IsType<ReplyStarted>(outcome).Reply));

        Assert.True(_chatActivity.IsIdle);
    }

    [Fact]
    public async Task A_reply_abandoned_halfway_does_not_leave_the_chat_busy()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Hal", "o!");
        var outcome = await CreateHandler(model).StartAsync(new SendChatMessageCommand(null, "Halo", null, Source: PlainChat), Ct);

        await using (var updates = Assert.IsType<ReplyStarted>(outcome).Reply.StreamAsync(Ct).GetAsyncEnumerator(Ct))
        {
            Assert.True(await updates.MoveNextAsync());
        }

        Assert.True(_chatActivity.IsIdle);
    }

    private SendChatMessageHandler CreateHandler(ScriptedChatModel model, IList<string>? modelsWithThinkingOff = null, double? temperature = null) =>
        new(
            _repository,
            model,
            _chatActivity,
            new SearchKnowledgeHandler(
                new InMemoryKnowledgeDocumentRepository(), new FakeTextEmbedder(), new InMemoryKnowledgeIndex(), new KnowledgeOptions()),
            new InMemoryKnowledgeDocumentRepository(),
            AttendanceTools.Empty(),
            EmployeeTools.Create(new FakeEmployeeFeed(), _clock),
            new ChatOptions
            {
                DefaultModel = DefaultModel,
                AllowedModels = [DefaultModel, FastModel],
                ModelsWithThinkingOff = modelsWithThinkingOff ?? [],
                Temperature = temperature,
                SystemPrompt = SystemPrompt,
                ContextWindowTokens = 4096,
                ReplyTokenReserve = 1024,
                MaxMessageLength = 100,
            },
            new KnowledgeOptions(),
            _clock,
            NoConnectors.Instance);

    private void AssertNothingHappened(ScriptedChatModel model)
    {
        Assert.Equal(0, _repository.SaveCount);
        Assert.Null(model.LastRequest);
    }

    private static async Task<List<ReplyUpdate>> CollectAsync(PendingReply reply)
    {
        var updates = new List<ReplyUpdate>();
        await foreach (var update in reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
