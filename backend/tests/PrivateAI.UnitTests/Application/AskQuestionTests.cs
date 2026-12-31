using System.Text.Json;
using Mediator;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.AskQuestion;
using PrivateAI.Chat.Application.GetAnswerSetup;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application;

/// <summary>What another module asks the chat (design R4, section 9): the user's way to an answer, with nothing saved.</summary>
public sealed class AskQuestionTests
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";

    private static readonly SourceId Weather = new("cuaca");
    private static readonly GenerationStats Stats = new(300, 20, TimeSpan.FromSeconds(1));
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryKnowledgeDocumentRepository _documents = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly StubToolbox _tools = new("cek_cuaca", "Garut: cerah");
    private readonly ChatOptions _options = new() { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = "Kamu asisten.", Temperature = 0.2 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_answer_is_given_with_the_source_it_came_from()
    {
        var answer = await AskAsync(ScriptedChatModel.Rounds(Picks("cuaca"), Calls(), Says("Besok cerah.")), "cuaca Garut besok?");

        Assert.Equal(new AnswerGiven(AnswerEnding.Answered, "Besok cerah.", "cuaca"), answer);
        Assert.Single(_tools.Calls);
    }

    [Fact]
    public async Task A_question_no_document_answers_ends_as_not_found()
    {
        _documents.Seed(TestDocuments.Ready("kebijakan-cuti.md"));

        var answer = await AskAsync(ScriptedChatModel.Rounds(Picks("dokumen")), "aturan parkir tamu?");

        Assert.Equal((AnswerEnding.NotFound, "documents"), (answer.Ending, answer.Source));
        Assert.NotEmpty(answer.Text!);
    }

    /// <summary>The user is told that no document has the code, whatever the model writes below it.</summary>
    [Fact]
    public async Task A_code_that_is_in_no_document_ends_as_not_found_too()
    {
        _documents.Seed(TestDocuments.Ready("kebijakan-cuti.md"));

        var answer = await AskAsync(ScriptedChatModel.Rounds(Picks("biasa"), Says("M-15 itu oli.")), "oli m-15 apa ?");

        Assert.Equal((AnswerEnding.NotFound, "chat"), (answer.Ending, answer.Source));
        Assert.Contains("M-15 itu oli.", answer.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_question_that_goes_on_from_another_is_asked_after_it()
    {
        var model = ScriptedChatModel.Rounds(
            Picks("cuaca"), Calls(), Says("Besok cerah."), Says("bagaimana cuaca Garut lusa?"), Calls(), Says("Lusa hujan."));

        var answer = await AskAsync(model, "kalau lusa?", before: "bagaimana cuaca Garut besok?");

        Assert.Equal(new AnswerGiven(AnswerEnding.Answered, "Lusa hujan.", "cuaca"), answer);
        Assert.Equal("bagaimana cuaca Garut lusa?", model.Requests[^1].Messages[^1].Content);
    }

    [Fact]
    public async Task A_question_that_is_answered_with_a_question_says_so()
    {
        var model = ScriptedChatModel.Rounds(
            Picks("cuaca"), Calls(), Says("Ada tiga."), Says("pesanan cuaca rak R-07 minggu lalu mana yang tertunda?"));

        var answer = await AskAsync(model, "mana yang tertunda?", before: "pesanan cuaca rak R-07 minggu lalu");

        Assert.Equal((AnswerEnding.AskedBack, "cuaca"), (answer.Ending, answer.Source));
        Assert.StartsWith("Maksudnya yang mana?", answer.Text, StringComparison.Ordinal);
    }

    /// <summary>What is measured with these questions only holds for the chat when the model cannot tell the two apart.</summary>
    [Fact]
    public async Task The_model_is_sent_what_the_chat_sends_it()
    {
        IReadOnlyList<ChatStreamUpdate>[] rounds =
            [Picks("cuaca"), Calls(), Says("Besok cerah."), Says("bagaimana cuaca Garut lusa?"), Calls(), Says("Lusa hujan.")];
        var chat = ScriptedChatModel.Rounds(rounds);
        var turns = Turns(chat);
        var first = (await turns.StartAsync(new SendChatMessageCommand(null, "bagaimana cuaca Garut besok?", null), Ct)).Reply;
        await ReadAsync(first);
        await ReadAsync((await turns.StartAsync(new SendChatMessageCommand(first.ConversationId, "kalau lusa?", null), Ct)).Reply);
        var asked = ScriptedChatModel.Rounds(rounds);

        await AskAsync(asked, "kalau lusa?", before: "bagaimana cuaca Garut besok?");

        Assert.Equal(6, chat.Requests.Count);
        Assert.Equal(chat.Requests.Select(request => JsonSerializer.Serialize(request)), asked.Requests.Select(request => JsonSerializer.Serialize(request)));
    }

    [Fact]
    public async Task No_conversation_is_made()
    {
        await AskAsync(ScriptedChatModel.Rounds(Picks("biasa"), Says("Halo!")), "halo");

        Assert.Empty(_conversations.Conversations);
    }

    // --- Without an answer ---

    [Theory]
    [InlineData(null)]
    [InlineData("bagaimana cuaca Garut besok?")]
    public async Task A_model_that_is_down_is_an_ending_with_its_code(string? before)
    {
        var down = ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "Ollama is not reachable."));

        var answer = await AskAsync(down, "kalau lusa?", before);

        Assert.Equal(new AnswerGiven(AnswerEnding.Failed, null, null, "Unavailable"), answer);
        Assert.Single(down.Requests); // without its first question, the second means something else
    }

    [Fact]
    public async Task A_bug_is_not_taken_for_an_answer() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(ScriptedChatModel.Failing(new InvalidOperationException()), "halo"));

    // --- What it answers with ---

    [Fact]
    public async Task The_setup_is_what_the_trace_of_an_answer_keeps()
    {
        var setup = await new GetAnswerSetupHandler(_options, ChatTurns.Versions).Handle(new AnswerSetupQuery(), Ct);

        Assert.Equal(new AnswerSetup(Model, 0.2, "prompts-1", "7", "folder-1", "commit-1"), setup);
    }

    private static IReadOnlyList<ChatStreamUpdate> Picks(string source) => [new ChatTextDelta($$"""{"sumber": "{{source}}"}"""), new ChatCompleted(Stats)];

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    private static IReadOnlyList<ChatStreamUpdate> Calls() =>
        [new ChatToolCallRequested(new("cek_cuaca", new Dictionary<string, string>())), new ChatCompleted(Stats)];

    private static async Task ReadAsync(ChatTurns.ChatReply reply)
    {
        await foreach (var _ in reply.StreamAsync(Ct))
        {
        }
    }

    private async Task<AnswerGiven> AskAsync(ScriptedChatModel model, string question, string? before = null) =>
        await new AskQuestionHandler(new ReplySender(Turns(model)), TestUser.BuiltIn, _options, new FixedTimeProvider(Now))
            .Handle(new AskQuestionQuery(question, before), Ct);

    private ChatTurns Turns(ScriptedChatModel model)
    {
        var clock = new FixedTimeProvider(Now);
        return new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            new KnowledgeSender(_documents, new FakeTextEmbedder(), _index, new KnowledgeOptions()),
            AttendanceTools.Empty(),
            EmployeesFile.Toolbox(hr: null, clock),
            _options,
            clock,
            new MadeUpSource(Weather.Value, toolbox: _tools, questions: new ConnectorQuestions(new ConnectorQuestionWords(["cuaca", "pesanan"]))));
    }

    /// <summary>Hands the one message the handler sends to the chat's own handler.</summary>
    private sealed class ReplySender(ChatTurns turns) : ISender
    {
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamCommand<TResponse> command, CancellationToken cancellationToken = default) =>
            command is WriteReplyCommand write
                ? (IAsyncEnumerable<TResponse>)turns.StreamAsync(write.Reply, cancellationToken)
                : throw new NotSupportedException();

        public ValueTask<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<TResponse> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<TResponse> Send<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<object?> Send(object message, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamQuery<TResponse> query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object message, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
