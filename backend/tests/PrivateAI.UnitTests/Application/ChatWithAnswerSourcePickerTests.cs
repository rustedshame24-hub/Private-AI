using PrivateAI.Application.Chat;
using PrivateAI.Application.Connectors;
using PrivateAI.Application.Employees;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;
using PrivateAI.Domain.Knowledge;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// Chat without a chosen answer source ("auto"): a round that is not shown picks it, then the reply is written from
/// that source (docs/arsitektur/03-hasil-ukur.md ("Pemilih sumber jawaban")).
/// </summary>
public sealed class ChatWithAnswerSourcePickerTests
{
    private const string DefaultModel = "llama3.1:8b-instruct-q4_K_M";
    private const string SystemPrompt = "Kamu asisten.";

    private static readonly DateTimeOffset T0 = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats PickStats = new(promptTokens: 900, completionTokens: 8, duration: TimeSpan.FromMilliseconds(400));
    private static readonly GenerationStats ReplyStats = new(promptTokens: 300, completionTokens: 20, duration: TimeSpan.FromSeconds(1));

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryKnowledgeDocumentRepository _documents = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly FixedTimeProvider _clock = new(T0);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Auto ---

    [Fact]
    public async Task Without_a_chosen_source_the_picker_runs_first_and_the_reply_comes_from_its_choice()
    {
        var model = ScriptedChatModel.Rounds(Picked("karyawan"), Reply("Ada 12 karyawan di Gudang."));

        var updates = await CollectAsync(await StartAsync(model, "berapa karyawan di Gudang?"));

        Assert.Equal(new ReplySourceChosen(AnswerSource.Employees, AnswerSourceChosenBy.Picker), updates[0]);
        Assert.NotNull(model.Requests[0].Choice);
        Assert.Null(model.Requests[0].Tools);
        Assert.Contains(model.Requests[1].Tools!, tool => tool.Name == EmployeeToolbox.EmployeesToolName);
        var saved = SavedReply();
        Assert.Equal(AnswerSource.Employees, saved.AnswerSource);
        Assert.Equal(PickStats.PromptTokens + ReplyStats.PromptTokens, saved.Stats!.PromptTokens);
    }

    [Fact]
    public async Task Source_auto_is_the_same_as_no_source()
    {
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("Halo!"));

        var updates = await CollectAsync(await StartAsync(model, "halo", source: "auto"));

        Assert.Equal(new ReplySourceChosen(AnswerSource.Chat, AnswerSourceChosenBy.Picker), updates[0]);
        Assert.StartsWith(SystemPrompt, model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(AnswerSource.Chat, SavedReply().AnswerSource);
    }

    // --- Plain chat ---

    [Fact]
    public async Task A_plain_chat_reply_is_told_what_else_can_be_asked_and_that_charts_are_pie_or_bar()
    {
        // Measured end to end: "ada pilihan chart apa aja?" as a first message is plain chat (decision 7 of the
        // design), and llama3.1:8b offered line charts and histograms the application cannot draw.
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("Absensi dan karyawan, sebagai pie atau bar."));

        await CollectAsync(await StartAsync(model, "ada pilihan chart apa aja?"));

        var prompt = model.Requests[1].Messages[0].Content;
        Assert.StartsWith(SystemPrompt, prompt, StringComparison.Ordinal);
        Assert.Contains("- Attendance (absensi):", prompt, StringComparison.Ordinal);
        Assert.Contains("- Employees (karyawan):", prompt, StringComparison.Ordinal);
        Assert.Contains("a pie chart or a bar chart; there are no other kinds of chart", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("- Company documents", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_a_ready_document_plain_chat_also_names_the_documents()
    {
        _documents.Seed(TestDocuments.Ready("kebijakan-cuti.pdf"));
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("Dokumen, absensi dan karyawan."));

        await CollectAsync(await StartAsync(model, "kamu bisa bantu apa saja?"));

        Assert.Contains("- Company documents", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Replies_from_a_data_source_are_not_given_the_list_of_what_else_can_be_asked()
    {
        var model = ScriptedChatModel.Rounds(Picked("karyawan"), Reply("Ada 12 karyawan di Gudang."));

        await CollectAsync(await StartAsync(model, "berapa karyawan di Gudang?"));

        Assert.DoesNotContain("- Attendance (absensi):", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_picker_is_told_the_answer_source_of_the_previous_reply()
    {
        var conversation = Conversation.Start("berapa karyawan di Gudang?", T0);
        conversation.AddAssistantMessage("12 orang.", DefaultModel, ReplyStats, T0, answerSource: AnswerSource.Employees);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Rounds(Picked("karyawan"), Reply("Tabel karyawan QC."));

        await CollectAsync(await StartAsync(model, "yang di QC saja", conversationId: conversation.Id));

        Assert.StartsWith("Previous answer source: karyawan\n", model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_ready_documents_the_picker_is_not_offered_them()
    {
        _documents.Seed(TestDocuments.Upload("masih-diproses.pdf"));
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("12 hari menurut UU."));

        await CollectAsync(await StartAsync(model, "berapa hari cuti tahunan?"));

        Assert.DoesNotContain("dokumen", model.Requests[0].Choice!.Values);
    }

    [Fact]
    public async Task Documents_picked_send_their_passages_before_the_reply_text()
    {
        var document = TestDocuments.Ready("kebijakan-cuti.pdf");
        _documents.Seed(document);
        _index.SearchHits = [new KnowledgeIndexHit(document.Id, 0, 1, "Cuti tahunan 12 hari.", 0.7)];
        var model = ScriptedChatModel.Rounds(Picked("dokumen"), Reply("12 hari [1]."));

        var updates = await CollectAsync(await StartAsync(model, "berapa hari cuti tahunan?"));

        Assert.Equal(new ReplySourceChosen(AnswerSource.Documents, AnswerSourceChosenBy.Picker), updates[0]);
        var found = Assert.IsType<ReplySourcesFound>(updates[1]);
        Assert.Equal("kebijakan-cuti.pdf", Assert.Single(found.Sources).FileName);
        Assert.IsType<ReplyText>(updates[2]);
        Assert.Contains("Cuti tahunan 12 hari.", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(AnswerSource.Documents, SavedReply().AnswerSource);
    }

    // --- The documents searched before the picker (step 4c of the design, section 3.9) ---

    [Fact]
    public async Task With_ready_documents_the_picker_is_told_the_closest_passage()
    {
        var document = TestDocuments.Ready("reset-kata-sandi.pdf");
        _documents.Seed(document);
        _index.SearchHits = [new KnowledgeIndexHit(document.Id, 0, 1, "Reset kata sandi lewat portal IT.", 0.7)];
        var model = ScriptedChatModel.Rounds(Picked("dokumen"), Reply("Lewat portal IT [1]."));

        await CollectAsync(await StartAsync(model, "cara reset password kantor?"));

        Assert.Contains(
            "Closest company document: reset-kata-sandi.pdf (similarity 0.70): \"Reset kata sandi lewat portal IT.\"",
            model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Documents_picked_are_answered_from_the_search_done_for_the_picker()
    {
        var document = TestDocuments.Ready("kebijakan-cuti.pdf");
        _documents.Seed(document);
        _index.SearchHits = [new KnowledgeIndexHit(document.Id, 0, 1, "Cuti tahunan 12 hari.", 0.7)];
        var model = ScriptedChatModel.Rounds(Picked("dokumen"), Reply("12 hari [1]."));

        await CollectAsync(await StartAsync(model, "berapa hari cuti tahunan?"));

        Assert.Equal("berapa hari cuti tahunan?", Assert.Single(_embedder.Queries));
        Assert.Contains("Cuti tahunan 12 hari.", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_search_before_the_picker_does_not_stop_the_reply()
    {
        // The documents may be down while the HR data is not: a question about employees must still be answered.
        _documents.Seed(TestDocuments.Ready("kebijakan-cuti.pdf"));
        var outage = new EmbeddingModelException(EmbeddingModelError.Unavailable, "Ollama is not reachable.");
        _embedder.QueryFailure = outage;
        var model = ScriptedChatModel.Rounds(Picked("karyawan"), Reply("Ada 12 karyawan di Gudang."));

        var updates = await CollectAsync(await StartAsync(model, "berapa karyawan di Gudang?"));

        var chosen = Assert.IsType<ReplySourceChosen>(updates[0]);
        Assert.Equal(AnswerSource.Employees, chosen.Source);
        Assert.Same(outage, chosen.DocumentSearchFailure);
        Assert.DoesNotContain("Closest company document", model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
        Assert.Equal("Ada 12 karyawan di Gudang.", SavedReply().Content);
    }

    [Fact]
    public async Task Without_ready_documents_nothing_is_searched_before_the_picker()
    {
        var model = ScriptedChatModel.Rounds(Picked("karyawan"), Reply("Ada 12 karyawan di Gudang."));

        await CollectAsync(await StartAsync(model, "berapa karyawan di Gudang?"));

        Assert.Empty(_embedder.Queries);
    }

    [Fact]
    public async Task A_source_named_in_the_request_is_not_searched_for_a_picker()
    {
        _documents.Seed(TestDocuments.Ready("kebijakan-cuti.pdf"));
        var model = ScriptedChatModel.Replying(ReplyStats, "Ada 12 karyawan di Gudang.");

        await CollectAsync(await StartAsync(model, "berapa karyawan di Gudang?", source: "employees"));

        Assert.Empty(_embedder.Queries);
    }

    [Fact]
    public async Task An_unusable_pick_keeps_the_previous_answer_source()
    {
        var conversation = Conversation.Start("siapa yang cuti kemarin?", T0);
        conversation.AddAssistantMessage("Rina cuti.", DefaultModel, ReplyStats, T0, answerSource: AnswerSource.Attendance);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Rounds(Reply("absensi saja"), Reply("Pie absensi."));

        var updates = await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        Assert.Equal(new ReplySourceChosen(AnswerSource.Attendance, AnswerSourceChosenBy.Fallback), updates[0]);
    }

    // --- A source chosen by the request ---

    [Theory]
    [InlineData("chat", AnswerSource.Chat)]
    [InlineData("documents", AnswerSource.Documents)]
    [InlineData("attendance", AnswerSource.Attendance)]
    [InlineData("employees", AnswerSource.Employees)]
    public async Task A_source_named_in_the_request_is_used_without_a_picker_round(string source, AnswerSource expected)
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Jawaban.");

        var updates = await CollectAsync(await StartAsync(model, "halo", source: source));

        Assert.Equal(new ReplySourceChosen(expected, AnswerSourceChosenBy.Request), updates[0]);
        Assert.Null(Assert.Single(model.Requests).Choice);
        Assert.Equal(expected, SavedReply().AnswerSource);
        Assert.Equal(ReplyStats, SavedReply().Stats);
    }

    [Fact]
    public async Task The_old_flags_still_choose_the_source()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Tidak ditemukan.");

        var updates = await CollectAsync(await StartAsync(model, "berapa hari cuti?", useKnowledge: true));

        Assert.Equal(new ReplySourceChosen(AnswerSource.Documents, AnswerSourceChosenBy.Request), updates[0]);
    }

    [Fact]
    public async Task A_flag_naming_the_same_source_as_source_is_accepted()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Tidak ditemukan.");

        var updates = await CollectAsync(await StartAsync(model, "berapa hari cuti?", source: "documents", useKnowledge: true));

        Assert.Equal(new ReplySourceChosen(AnswerSource.Documents, AnswerSourceChosenBy.Request), updates[0]);
    }

    // --- Rejected: nothing saved, model never asked ---

    [Theory]
    [InlineData("notion")]
    [InlineData("Absensi")]
    [InlineData("")]
    public async Task An_unknown_source_is_rejected(string source)
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Tidak terpakai.");

        var outcome = await SendAsync(model, "halo", source: source);

        Assert.Equal("source", Assert.IsType<InvalidChatInput>(outcome).Field);
        Assert.Equal(0, _conversations.SaveCount);
        Assert.Empty(model.Requests);
    }

    [Theory]
    [InlineData("attendance")]
    [InlineData("auto")]
    public async Task A_flag_naming_another_source_than_source_is_rejected(string source)
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Tidak terpakai.");

        var outcome = await SendAsync(model, "halo", source: source, useKnowledge: true);

        Assert.Equal("source", Assert.IsType<InvalidChatInput>(outcome).Field);
        Assert.Equal(0, _conversations.SaveCount);
    }

    // --- Documents searched inside the reply ---

    [Fact]
    public async Task A_search_outage_ends_the_reply_with_the_question_saved()
    {
        _embedder.QueryFailure = new EmbeddingModelException(EmbeddingModelError.Unavailable, "Ollama is not reachable.");
        var model = ScriptedChatModel.Replying(ReplyStats, "Tidak terpakai.");
        var reply = await StartAsync(model, "berapa hari cuti?", source: "documents");

        await Assert.ThrowsAsync<EmbeddingModelException>(() => CollectAsync(reply));

        Assert.Single(_conversations.Conversations.Single().Messages);
        Assert.Empty(model.Requests);
    }

    private static IReadOnlyList<ChatStreamUpdate> Picked(string label) =>
        [new ChatTextDelta($$"""{"sumber": "{{label}}"}"""), new ChatCompleted(PickStats)];

    private static IReadOnlyList<ChatStreamUpdate> Reply(string text) =>
        [new ChatTextDelta(text), new ChatCompleted(ReplyStats)];

    private async Task<PendingReply> StartAsync(
        ScriptedChatModel model, string message, string? source = null, bool useKnowledge = false, Guid? conversationId = null) =>
        Assert.IsType<ReplyStarted>(await SendAsync(model, message, source, useKnowledge, conversationId)).Reply;

    private async Task<StartReplyOutcome> SendAsync(
        ScriptedChatModel model, string message, string? source = null, bool useKnowledge = false, Guid? conversationId = null)
    {
        var knowledgeOptions = new KnowledgeOptions();
        var handler = new SendChatMessageHandler(
            _conversations,
            model,
            new ChatActivity(),
            new SearchKnowledgeHandler(_documents, _embedder, _index, knowledgeOptions),
            _documents,
            AttendanceTools.Empty(),
            EmployeeTools.Create(new FakeEmployeeFeed(), _clock),
            new ChatOptions
            {
                DefaultModel = DefaultModel,
                AllowedModels = [DefaultModel],
                SystemPrompt = SystemPrompt,
                ContextWindowTokens = 4096,
                ReplyTokenReserve = 1024,
                MaxMessageLength = 100,
            },
            knowledgeOptions,
            _clock,
            NoConnectors.Instance);

        return await handler.StartAsync(new SendChatMessageCommand(conversationId, message, null, useKnowledge, Source: source), Ct);
    }

    private Message SavedReply() => _conversations.Conversations.Single().Messages[^1];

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
