using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>Every question keeps how it was answered (design R4, section 6), whichever way that was.</summary>
public sealed class AnswerTraceTests
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";

    private static readonly SourceId Weather = new("cuaca");
    private static readonly GenerationStats Picked = new(500, 5, TimeSpan.FromSeconds(0.5));
    private static readonly GenerationStats Wrote = new(300, 20, TimeSpan.FromSeconds(1));
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryKnowledgeDocumentRepository _documents = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private readonly StubToolbox _tools = new("cek_cuaca", "Siti Aminah (K-002): cerah");
    private ChatTurns? _turns;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Conversation Conversation => _conversations.Conversations.Single();

    /// <summary>The trace of the last question.</summary>
    private AnswerTrace Trace => Conversation.Messages.Last(message => message.Role == MessageRole.User).Trace!;

    [Fact]
    public async Task An_answer_from_the_model_alone_keeps_who_chose_the_source_and_what_it_was_made_with()
    {
        await AskAsync(ScriptedChatModel.Rounds(Picks("biasa"), Says("Halo!")), "halo");

        var (question, reply) = (Conversation.Messages[0], Conversation.Messages[1]);
        Assert.Equal((question.Id, reply.Id), (Trace.QuestionId, Trace.ReplyId));
        Assert.Equal((AnswerOutcome.Answered, MessageKind.First), (Trace.Outcome, Trace.Kind));
        Assert.Equal((BuiltInSources.Chat, AnswerSourceChosenBy.Picker), (Trace.Source, Trace.ChosenBy));
        Assert.Equal((Model, 0.2, ChatTurns.Versions), (Trace.Model, Trace.Temperature, Trace.Versions));
        Assert.Equal(Now, Trace.StartedAt);
        Assert.Equal([AnswerStepKind.PickSource, AnswerStepKind.Prepare, AnswerStepKind.Answer], Steps);
        Assert.Empty(Trace.Problems);
        Assert.Null(Trace.Failure);
        Assert.Null(reply.Trace);
    }

    [Fact]
    public async Task The_steps_have_the_tokens_of_the_whole_reply()
    {
        await AskAsync(ScriptedChatModel.Rounds(Picks("cuaca"), Calls(), Says("Cerah.")), "cuaca besok?");

        var stats = Conversation.Messages[1].Stats!;
        Assert.Equal(
            [AnswerStepKind.PickSource, AnswerStepKind.Prepare, AnswerStepKind.ChooseTool, AnswerStepKind.RunTool, AnswerStepKind.Answer], Steps);
        Assert.Equal(
            (stats.PromptTokens, stats.CompletionTokens), (Trace.Steps.Sum(step => step.PromptTokens), Trace.Steps.Sum(step => step.CompletionTokens)));
        Assert.Equal((500, 5), (Trace.Steps[0].PromptTokens, Trace.Steps[0].CompletionTokens));
        Assert.All(Trace.Steps, step => Assert.True(step.Duration >= TimeSpan.Zero));
        Assert.True(Trace.Duration >= Trace.Steps.Max(step => step.Duration));
    }

    [Fact]
    public async Task A_question_no_document_answers_is_a_problem_although_nothing_went_wrong()
    {
        await AskAsync(ScriptedChatModel.Rounds(Says("Rendang.")), "bagaimana resep rendang padang?", BuiltInSources.Documents.Value);

        Assert.Equal((AnswerOutcome.NotFound, AnswerSourceChosenBy.Request), (Trace.Outcome, Trace.ChosenBy));
        Assert.Equal([AnswerProblem.NotFound], Trace.Problems);
        Assert.Equal([AnswerStepKind.Prepare], Steps);
        Assert.Equal(Conversation.Messages[1].Id, Trace.ReplyId);
    }

    /// <summary>The model answered, but the user was told first that the code is in no document.</summary>
    [Fact]
    public async Task A_code_that_is_in_no_document_is_a_problem_of_a_plain_answer_too()
    {
        SeedDocument();

        await AskAsync(ScriptedChatModel.Rounds(Picks("biasa"), Says("M-15 itu oli.")), "oli m-15 apa ?");

        Assert.Equal((AnswerOutcome.Answered, BuiltInSources.Chat), (Trace.Outcome, Trace.Source));
        Assert.Equal([AnswerProblem.NotFound], Trace.Problems);
        Assert.Equal([AnswerStepKind.Search, AnswerStepKind.PickSource, AnswerStepKind.Prepare, AnswerStepKind.Answer], Steps);
    }

    [Theory]
    [InlineData("12 hari [1].", false)]
    [InlineData("15 hari [1].", true)]
    [InlineData("12 hari [2].", true)]
    public async Task What_has_to_be_checked_in_an_answer_is_a_problem(string answer, bool needsCheck)
    {
        var document = SeedDocument();
        _index.SearchHits = [TestChunks.Hit(document.Id, 0, null, "Karyawan tetap mendapat 12 hari cuti tahunan.", 0.7)];

        await AskAsync(ScriptedChatModel.Rounds(Says(answer)), "cuti tahunan berapa hari?", BuiltInSources.Documents.Value);

        Assert.Equal(AnswerOutcome.Answered, Trace.Outcome);
        Assert.Equal(needsCheck ? [AnswerProblem.NeedsCheck] : [], Trace.Problems);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_tool_that_failed_is_a_problem(bool succeeds)
    {
        var tools = new StubToolbox("cek_cuaca", "cerah") { Succeeds = succeeds };

        await AskAsync(ScriptedChatModel.Rounds(Calls(), Says("Cerah.")), "cuaca besok?", Weather.Value, tools);

        Assert.Equal(succeeds ? [] : [AnswerProblem.ToolFailed], Trace.Problems);
    }

    [Fact]
    public async Task A_rewrite_that_was_refused_is_kept_with_what_was_wrong_with_it()
    {
        SeedAnswered("bagaimana cuaca Garut besok?");
        _tools.Refuses["cuaca Garut besok"] = ["it lost \"lusa\" of the last message"];

        await AskAsync(
            ScriptedChatModel.Rounds(Says("cuaca Garut besok"), Says("bagaimana cuaca Garut lusa?"), Says("Hujan.")), "kalau lusa?", Weather.Value);

        Assert.Equal(MessageKind.FollowUp, Trace.Kind);
        var refused = Assert.Single(Trace.RefusedRewrites);
        Assert.Equal("cuaca Garut besok", refused.Text);
        Assert.Equal([RewriteProblemKind.LostWords], refused.Problems);
        Assert.Equal([AnswerStepKind.Prepare, AnswerStepKind.Rewrite, AnswerStepKind.Rewrite, AnswerStepKind.Answer], Steps);
        Assert.Equal(Conversation.Messages[^1].Stats!.PromptTokens, Trace.Steps.Sum(step => step.PromptTokens)); // the rewrites that are not shown too
        Assert.Empty(Trace.Problems);
    }

    [Fact]
    public async Task A_question_the_user_was_asked_to_choose_from_is_no_problem()
    {
        SeedAnswered("pesanan cuaca rak R-07 minggu lalu");

        await AskAsync(
            ScriptedChatModel.Rounds(Says("pesanan cuaca rak R-07 minggu lalu mana yang tertunda?")), "mana yang tertunda?", Weather.Value);

        Assert.NotNull(Conversation.Messages[^1].Choices);
        Assert.Equal((AnswerOutcome.AskedBack, MessageKind.Unclear), (Trace.Outcome, Trace.Kind));
        Assert.Empty(Trace.Problems);
    }

    /// <summary>Why the picker chose without the closest passage, which may be why it chose wrong.</summary>
    [Fact]
    public async Task A_source_that_could_not_look_before_the_picker_is_named_with_the_reason()
    {
        var down = new MadeUpSource("cuaca", failure: new InvalidOperationException("Siti Aminah"));

        await AskAsync(ScriptedChatModel.Rounds(Picks("biasa"), Says("Halo!")), "halo", source: null, added: down);

        Assert.Equal("InvalidOperationException", Trace.HintFailure);
        Assert.Empty(Trace.Problems);
    }

    /// <summary>The systems' data is not copied to the application's database; what the model wrote about it is in the reply.</summary>
    [Fact]
    public async Task What_a_tool_found_is_nowhere_in_the_trace()
    {
        await AskAsync(ScriptedChatModel.Rounds(Picks("cuaca"), Calls(("kota", "Garut")), Says("Kata Siti Aminah (K-002), cerah.")), "cuaca besok?");

        var trace = System.Text.Json.JsonSerializer.Serialize(Trace);

        Assert.Contains("K-002", Conversation.Messages[1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Siti", trace, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("K-002", trace, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Garut", trace, StringComparison.OrdinalIgnoreCase);
    }

    // --- Without an answer ---

    [Fact]
    public async Task A_model_that_fails_leaves_the_reason_and_the_step_it_failed_in()
    {
        var down = ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "Ollama is not reachable."));

        await Assert.ThrowsAsync<ChatModelException>(() => AskAsync(down, "halo", BuiltInSources.Chat.Value));

        Assert.Equal((AnswerOutcome.Failed, "Unavailable", null), (Trace.Outcome, Trace.Failure, Trace.ReplyId));
        Assert.Equal([AnswerProblem.NoAnswer], Trace.Problems);
        Assert.Equal([AnswerStepKind.Prepare, AnswerStepKind.Answer], Steps);
        Assert.Equal((0, 0), (Trace.Steps[^1].PromptTokens, Trace.Steps[^1].CompletionTokens));
    }

    [Fact]
    public async Task A_failure_before_the_source_is_chosen_leaves_what_was_known_by_then()
    {
        var down = ScriptedChatModel.Failing(new ChatModelException(ChatModelError.ModelNotFound, "Pull the model first."));

        await Assert.ThrowsAsync<ChatModelException>(() => AskAsync(down, "halo"));

        Assert.Equal((AnswerOutcome.Failed, "ModelNotFound"), (Trace.Outcome, Trace.Failure));
        Assert.Equal((null, null, null), (Trace.Source, Trace.ChosenBy, Trace.Kind));
        Assert.Equal([AnswerStepKind.PickSource], Steps);
    }

    [Theory]
    [InlineData(true, "EmbeddingUnavailable")]
    [InlineData(false, "KnowledgeIndexUnavailable")]
    public async Task A_search_that_fails_leaves_which_part_of_it_did(bool embedding, string code)
    {
        SeedDocument();
        if (embedding)
        {
            _embedder.QueryFailure = new EmbeddingModelException(EmbeddingModelError.Unavailable, "Ollama is not reachable.");
        }
        else
        {
            _index.Failure = new KnowledgeIndexException("Qdrant is not reachable.");
        }

        await Assert.ThrowsAnyAsync<Exception>(() => AskAsync(ScriptedChatModel.Rounds(Says("x")), "cuti berapa hari?", BuiltInSources.Documents.Value));

        Assert.Equal((AnswerOutcome.Failed, code, BuiltInSources.Documents), (Trace.Outcome, Trace.Failure, Trace.Source));
        Assert.Equal([AnswerStepKind.Prepare], Steps);
    }

    /// <summary>A bug has no code; its message may hold anything, such as what was asked.</summary>
    [Fact]
    public async Task A_bug_is_named_by_its_type_and_not_by_its_message()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => AskAsync(ScriptedChatModel.Failing(new InvalidOperationException("Siti Aminah")), "halo", BuiltInSources.Chat.Value));

        Assert.Equal("InvalidOperationException", Trace.Failure);
    }

    [Fact]
    public async Task A_model_that_writes_nothing_failed_too()
    {
        await Assert.ThrowsAsync<ChatModelException>(() => AskAsync(ScriptedChatModel.Rounds(Says(" ")), "halo", BuiltInSources.Chat.Value));

        Assert.Equal((AnswerOutcome.Failed, "Failed", null), (Trace.Outcome, Trace.Failure, Trace.ReplyId));
        Assert.Equal(20, Trace.Steps[^1].CompletionTokens);
    }

    /// <summary>The API gives the stream up when the user presses Hentikan or closes the page.</summary>
    [Fact]
    public async Task A_reply_the_user_stopped_is_no_problem()
    {
        await foreach (var update in (await StartAsync(ScriptedChatModel.Rounds(Says("Halo!")), "halo", BuiltInSources.Chat.Value)).StreamAsync(Ct))
        {
            if (update is ReplyText)
            {
                break;
            }
        }

        Assert.Equal((AnswerOutcome.Stopped, null, null), (Trace.Outcome, Trace.Failure, Trace.ReplyId));
        Assert.Empty(Trace.Problems);
        Assert.Equal([AnswerStepKind.Prepare, AnswerStepKind.Answer], Steps);
        Assert.Single(Conversation.Messages);
    }

    [Fact]
    public async Task A_cancelled_request_is_stopped_and_still_saved()
    {
        using var request = new CancellationTokenSource();
        var reply = await StartAsync(ScriptedChatModel.Failing(new OperationCanceledException()), "halo", BuiltInSources.Chat.Value);
        var saves = _conversations.SaveCount;
        await request.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in reply.StreamAsync(request.Token))
            {
            }
        });

        Assert.Equal(AnswerOutcome.Stopped, Trace.Outcome);
        Assert.Equal((1, CancellationToken.None), (_conversations.SaveCount - saves, _conversations.LastSaveToken));
    }

    /// <summary>The user is told what went wrong first; the trace is only for later.</summary>
    [Fact]
    public async Task A_trace_that_cannot_be_saved_does_not_hide_why_there_is_no_answer()
    {
        var reply = await StartAsync(
            ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "Ollama is not reachable.")), "halo", BuiltInSources.Chat.Value);
        _conversations.SaveFailure = new InvalidOperationException("The database is down.");

        await Assert.ThrowsAsync<ChatModelException>(async () =>
        {
            await foreach (var _ in reply.StreamAsync(Ct))
            {
            }
        });

        Assert.Same(_conversations.SaveFailure, Assert.Single(_turns!.UnsavedTraces.Failures));
    }

    /// <summary>The database refused the reply together with its trace, so there is nothing left to save the trace with.</summary>
    [Fact]
    public async Task An_answer_that_cannot_be_saved_fails_with_its_own_reason()
    {
        var reply = await StartAsync(ScriptedChatModel.Rounds(Says("Halo!")), "halo", BuiltInSources.Chat.Value);
        _conversations.SaveFailure = new ConversationConflictException(reply.ConversationId, new InvalidOperationException());

        await Assert.ThrowsAsync<ConversationConflictException>(async () =>
        {
            await foreach (var _ in reply.StreamAsync(Ct))
            {
            }
        });

        Assert.Empty(_turns!.UnsavedTraces.Failures);
    }

    [Fact]
    public async Task Asking_again_after_a_failure_gets_a_trace_of_its_own()
    {
        var down = ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "Ollama is not reachable."));
        await Assert.ThrowsAsync<ChatModelException>(() => AskAsync(down, "halo", BuiltInSources.Chat.Value));

        await AskAsync(ScriptedChatModel.Rounds(Says("Halo!")), "halo", BuiltInSources.Chat.Value);

        Assert.Equal([AnswerOutcome.Failed, AnswerOutcome.Answered], Conversation.Messages.Select(message => message.Trace?.Outcome).OfType<AnswerOutcome>());
    }

    private IEnumerable<AnswerStepKind> Steps => Trace.Steps.Select(step => step.Kind);

    private static IReadOnlyList<ChatStreamUpdate> Picks(string source) => [new ChatTextDelta($$"""{"sumber": "{{source}}"}"""), new ChatCompleted(Picked)];

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Wrote)];

    private static IReadOnlyList<ChatStreamUpdate> Calls(params (string Name, string Value)[] arguments) =>
        [new ChatToolCallRequested(new("cek_cuaca", arguments.ToDictionary(argument => argument.Name, argument => argument.Value))), new ChatCompleted(Wrote)];

    private KnowledgeDocument SeedDocument()
    {
        var document = TestDocuments.Ready("kebijakan-cuti.md");
        _documents.Seed(document);
        return document;
    }

    private void SeedAnswered(string question)
    {
        var conversation = Chat.Domain.Conversation.Start(question, Now);
        conversation.AddAssistantMessage("Besok cerah.", Model, Wrote, Now, answerSource: Weather);
        _conversations.Seed(conversation);
    }

    /// <summary>Asks and waits for the whole reply.</summary>
    private async Task AskAsync(ScriptedChatModel model, string message, string? source = null, StubToolbox? tools = null, MadeUpSource? added = null)
    {
        await foreach (var _ in (await StartAsync(model, message, source, tools, added)).StreamAsync(Ct))
        {
        }
    }

    /// <summary>Asks in the one conversation there is, or starts it.</summary>
    private async Task<ChatTurns.ChatReply> StartAsync(
        ScriptedChatModel model, string message, string? source = null, StubToolbox? tools = null, MadeUpSource? added = null)
    {
        _turns = new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            new KnowledgeSender(_documents, _embedder, _index, new KnowledgeOptions()),
            AttendanceTools.Empty(),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = "Kamu asisten.", Temperature = 0.2 },
            _clock,
            added ?? new MadeUpSource("cuaca", toolbox: tools ?? _tools, questions: new ConnectorQuestions(new ConnectorQuestionWords(["cuaca", "pesanan"]))));
        var id = _conversations.Conversations.SingleOrDefault()?.Id;
        return (await _turns.StartAsync(new SendChatMessageCommand(id, message, null, source), Ct)).Reply;
    }
}
