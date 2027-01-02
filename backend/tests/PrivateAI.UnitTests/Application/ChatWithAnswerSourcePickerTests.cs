using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Search;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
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

        Assert.Equal(new ReplySourceChosen(EmployeesFile.Id, AnswerSourceChosenBy.Picker, "Karyawan"), updates[0]);
        Assert.NotNull(model.Requests[0].Choice);
        Assert.Null(model.Requests[0].Tools);
        Assert.Contains(model.Requests[1].Tools!, tool => tool.Name == EmployeesFile.ListTool);
        var saved = SavedReply();
        Assert.Equal(EmployeesFile.Id, saved.AnswerSource);
        Assert.Equal(PickStats.PromptTokens + ReplyStats.PromptTokens, saved.Stats!.PromptTokens);
    }

    [Fact]
    public async Task Source_auto_is_the_same_as_no_source()
    {
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("Halo!"));

        var updates = await CollectAsync(await StartAsync(model, "halo", source: "auto"));

        Assert.Equal(new ReplySourceChosen(BuiltInSources.Chat, AnswerSourceChosenBy.Picker, "Biasa"), updates[0]);
        Assert.StartsWith(SystemPrompt, model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(BuiltInSources.Chat, SavedReply().AnswerSource);
    }

    // --- Plain chat ---

    [Fact]
    public async Task A_plain_chat_reply_is_told_what_else_can_be_asked_and_which_charts_there_are()
    {
        // Measured end to end: "ada pilihan chart apa aja?" as a first message is plain chat (decision 7 of the
        // design), and llama3.1:8b offered line charts and histograms the application cannot draw.
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("Absensi dan karyawan, sebagai pie atau bar."));

        await CollectAsync(await StartAsync(model, "ada pilihan chart apa aja?"));

        var prompt = model.Requests[1].Messages[0].Content;
        Assert.StartsWith(SystemPrompt, prompt, StringComparison.Ordinal);
        Assert.Contains("- Attendance (absensi):", prompt, StringComparison.Ordinal);
        Assert.Contains("- Employees (karyawan):", prompt, StringComparison.Ordinal);
        Assert.Contains("a line chart for what is counted over time; there are no other kinds of chart", prompt, StringComparison.Ordinal);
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
        conversation.AddAssistantMessage("12 orang.", DefaultModel, ReplyStats, T0, answerSource: EmployeesFile.Id);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Rounds(Picked("karyawan"), Reply("Tabel karyawan QC."));

        await CollectAsync(await StartAsync(model, "siapa saja di QC?", conversationId: conversation.Id));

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
        _index.SearchHits = [TestChunks.Hit(document.Id, 0, 1, "Cuti tahunan 12 hari.", 0.7)];
        var model = ScriptedChatModel.Rounds(Picked("dokumen"), Reply("12 hari [1]."));

        var updates = await CollectAsync(await StartAsync(model, "berapa hari cuti tahunan?"));

        Assert.Equal(new ReplySourceChosen(BuiltInSources.Documents, AnswerSourceChosenBy.Picker, "Dokumen"), updates[0]);
        var found = Assert.IsType<ReplySourcesFound>(updates[1]);
        Assert.Equal("kebijakan-cuti.pdf", Assert.Single(found.Sources).FileName);
        Assert.IsType<ReplyText>(updates[2]);
        Assert.Contains("Cuti tahunan 12 hari.", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(BuiltInSources.Documents, SavedReply().AnswerSource);
    }

    // --- The documents searched before the picker (step 4c of the design, section 3.9) ---

    [Fact]
    public async Task With_ready_documents_the_picker_is_told_the_closest_passage()
    {
        var document = TestDocuments.Ready("reset-kata-sandi.pdf");
        _documents.Seed(document);
        _index.SearchHits = [TestChunks.Hit(document.Id, 0, 1, "Reset kata sandi lewat portal IT.", 0.7)];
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
        _index.SearchHits = [TestChunks.Hit(document.Id, 0, 1, "Cuti tahunan 12 hari.", 0.7)];
        var model = ScriptedChatModel.Rounds(Picked("dokumen"), Reply("12 hari [1]."));

        await CollectAsync(await StartAsync(model, "berapa hari cuti tahunan?"));

        Assert.Equal("berapa hari cuti tahunan?", Assert.Single(_embedder.Queries));
        Assert.Contains("Cuti tahunan 12 hari.", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    /// <summary>"Oli M-15 apa?" is plain chat to the picker, as no document is close, and the model then talks around it.</summary>
    [Fact]
    public async Task Plain_chat_about_a_code_that_no_document_mentions_starts_with_saying_so()
    {
        _documents.Seed(TestDocuments.Ready("m-08.md"));
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("Oli mesin dipilih menurut buku petunjuknya."));

        var updates = await CollectAsync(await StartAsync(model, "oli M-15 apa ?"));

        const string Expected = "M-15 tidak ditemukan di dokumen perusahaan.\n\nOli mesin dipilih menurut buku petunjuknya.";
        Assert.Equal(Expected, string.Concat(updates.OfType<ReplyText>().Select(update => update.Text)));
        Assert.Equal(Expected, SavedReply().Content);
    }

    [Fact]
    public async Task A_model_that_writes_nothing_after_that_still_failed()
    {
        _documents.Seed(TestDocuments.Ready("m-08.md"));
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply(" "));

        await Assert.ThrowsAsync<ChatModelException>(async () => await CollectAsync(await StartAsync(model, "oli M-15 apa ?")));
    }

    [Fact]
    public async Task A_source_that_has_the_code_is_not_told_that_the_documents_do_not()
    {
        _documents.Seed(TestDocuments.Ready("m-08.md"));
        var model = ScriptedChatModel.Rounds(Picked("karyawan"), Reply("Ada 1 karyawan."));

        await CollectAsync(await StartAsync(model, "siapa EMP-0012 ?"));

        Assert.Equal("Ada 1 karyawan.", SavedReply().Content);
    }

    [Fact]
    public async Task Documents_picked_for_a_code_that_none_mentions_name_it_without_another_round()
    {
        _documents.Seed(TestDocuments.Ready("m-08.md"));
        var model = ScriptedChatModel.Rounds(Picked("dokumen"));

        await CollectAsync(await StartAsync(model, "oli M-15 dan M-16 apa ?"));

        Assert.Single(model.Requests);
        Assert.StartsWith("M-15 dan M-16 tidak ditemukan di dokumen mana pun.", SavedReply().Content, StringComparison.Ordinal);
        Assert.Equal(PickStats, SavedReply().Stats);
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
        Assert.Equal(EmployeesFile.Id, chosen.Source);
        Assert.Same(outage, chosen.HintFailure);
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
        conversation.AddAssistantMessage("Rina cuti.", DefaultModel, ReplyStats, T0, answerSource: AttendanceFile.Id);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Rounds(Reply("absensi saja"), Reply("Pie absensi."));

        var updates = await CollectAsync(await StartAsync(model, "siapa yang di Gudang?", conversationId: conversation.Id));

        Assert.Equal(new ReplySourceChosen(AttendanceFile.Id, AnswerSourceChosenBy.Fallback, "Absensi"), updates[0]);
    }

    /// <summary>In the chats of the project owner "siapa saja ?" after a question about attendance was answered from employees.</summary>
    [Fact]
    public async Task A_clear_follow_up_stays_with_the_previous_answer_source_without_a_picker_round()
    {
        var conversation = Conversation.Start("berapa orang yang tidak hadir di Gudang kemarin?", T0);
        conversation.AddAssistantMessage("2 orang.", DefaultModel, ReplyStats, T0, answerSource: AttendanceFile.Id);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Rounds(Reply("siapa saja yang tidak hadir di Gudang kemarin?"), Reply("Rina dan Agus."));

        var updates = await CollectAsync(await StartAsync(model, "siapa saja ?", conversationId: conversation.Id));

        Assert.Equal(new ReplySourceChosen(AttendanceFile.Id, AnswerSourceChosenBy.Conversation, "Absensi"), updates[0]);
        Assert.All(model.Requests, request => Assert.Null(request.Choice));
        Assert.Empty(_embedder.Queries);
    }

    // --- Follow-ups about the documents (R3b) ---

    [Fact]
    public async Task A_clear_follow_up_about_the_documents_is_searched_with_the_question_before_it_and_needs_no_picker()
    {
        var conversation = SeedLeaveConversation();
        var model = ScriptedChatModel.Rounds(Reply("Lewat atasan [1]."), Reply("Atasan langsung [1]."));

        var updates = await CollectAsync(await StartAsync(model, "cara mengajukannya gimana ?", conversationId: conversation.Id));

        Assert.Equal(new ReplySourceChosen(BuiltInSources.Documents, AnswerSourceChosenBy.Conversation, "Dokumen"), updates[0]);
        Assert.Equal(["berapa hari cuti tahunan? cara mengajukannya gimana ?"], _embedder.Queries);
        var request = Assert.Single(model.Requests);
        Assert.Null(request.Choice);
        Assert.Equal(
            [
                "berapa hari cuti tahunan?",
                "12 hari [1].",
                "berapa hari cuti tahunan? cara mengajukannya gimana ?\n\n(Answer only the last question: \"cara mengajukannya gimana ?\")",
            ],
            request.Messages.Skip(1).Select(turn => turn.Content));
        Assert.Equal("cara mengajukannya gimana ?", conversation.Messages[^2].Content); // what the user sees stays as typed

        await CollectAsync(await StartAsync(model, "siapa yang menyetujuinya ?", conversationId: conversation.Id));

        Assert.Equal("berapa hari cuti tahunan? cara mengajukannya gimana ? siapa yang menyetujuinya ?", _embedder.Queries[^1]);
        Assert.Equal("cara mengajukannya gimana ?", model.Requests[^1].Messages[^3].Content);
    }

    [Fact]
    public async Task A_question_with_a_topic_of_its_own_goes_to_the_picker_and_is_searched_alone()
    {
        var conversation = SeedLeaveConversation();
        var model = ScriptedChatModel.Rounds(Picked("dokumen"), Reply("Ke titik kumpul [1]."));

        await CollectAsync(await StartAsync(model, "alarm kebakaran bunyi harus ngapain ?", conversationId: conversation.Id));

        Assert.Equal(["alarm kebakaran bunyi harus ngapain ?"], _embedder.Queries);
        Assert.Null(conversation.Messages[^2].StandaloneQuestion);
    }

    /// <summary>"Siapa yang menyetujui?" may be about anything, so the picker sees it alone; the documents then get both questions.</summary>
    [Fact]
    public async Task A_message_that_may_go_on_goes_to_the_picker_and_is_searched_with_the_question_before_it_once_picked()
    {
        var conversation = SeedLeaveConversation();
        var model = ScriptedChatModel.Rounds(Picked("dokumen"), Reply("Atasan langsung [1]."));

        var updates = await CollectAsync(await StartAsync(model, "siapa yang menyetujui ?", conversationId: conversation.Id));

        Assert.Equal(AnswerSourceChosenBy.Picker, Assert.IsType<ReplySourceChosen>(updates[0]).ChosenBy);
        Assert.Equal(["siapa yang menyetujui ?", "berapa hari cuti tahunan? siapa yang menyetujui ?"], _embedder.Queries);
        Assert.Equal("berapa hari cuti tahunan? siapa yang menyetujui ?", conversation.Messages[^2].StandaloneQuestion);
    }

    /// <summary>"Karyawan" is also what another source has data about. The picker is told what both questions together find.</summary>
    [Fact]
    public async Task A_follow_up_about_the_documents_that_names_the_data_of_another_source_goes_to_the_picker()
    {
        var conversation = SeedLeaveConversation();
        var model = ScriptedChatModel.Rounds(Picked("dokumen"), Reply("6 hari [1]."));

        await CollectAsync(await StartAsync(model, "kalau karyawan kontrak ?", conversationId: conversation.Id));

        Assert.Equal(["berapa hari cuti tahunan? kalau karyawan kontrak ?"], _embedder.Queries); // once, also for the answer
        Assert.Contains("Closest company document: kebijakan-cuti.pdf", model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bikin pie per departemen")]
    [InlineData("oke makasih")]
    [InlineData("kamu bisa apa ?")]
    public async Task What_the_documents_cannot_answer_still_goes_to_the_picker(string message)
    {
        var conversation = SeedLeaveConversation();
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("Oke."));

        var updates = await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(new ReplySourceChosen(BuiltInSources.Chat, AnswerSourceChosenBy.Picker, "Biasa"), updates[0]);
    }

    private Conversation SeedLeaveConversation()
    {
        var document = TestDocuments.Ready("kebijakan-cuti.pdf");
        _documents.Seed(document);
        _index.SearchHits = [TestChunks.Hit(document.Id, 0, 1, "Cuti tahunan 12 hari, diajukan ke atasan langsung.", 0.7)];
        var conversation = Conversation.Start("berapa hari cuti tahunan?", T0);
        conversation.AddAssistantMessage("12 hari [1].", DefaultModel, ReplyStats, T0, answerSource: BuiltInSources.Documents);
        _conversations.Seed(conversation);
        return conversation;
    }

    /// <summary>It starts like a follow-up, but it is about the data of another source; which one is for the picker to say.</summary>
    [Fact]
    public async Task A_follow_up_that_names_the_data_of_another_source_goes_to_the_picker()
    {
        var conversation = Conversation.Start("siapa yang cuti kemarin?", T0);
        conversation.AddAssistantMessage("Rina cuti.", DefaultModel, ReplyStats, T0, answerSource: AttendanceFile.Id);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Rounds(Picked("karyawan"), Reply("Ada 12."));

        var updates = await CollectAsync(await StartAsync(model, "kalau karyawan Gudang ada berapa?", conversationId: conversation.Id));

        Assert.Equal(new ReplySourceChosen(EmployeesFile.Id, AnswerSourceChosenBy.Picker, "Karyawan"), updates[0]);
        Assert.Equal("kalau karyawan Gudang ada berapa?", model.Requests[1].Messages[^1].Content);
    }

    /// <summary>After thanks it is not certain that it goes on, so the picker is asked; then it still goes on from the data.</summary>
    [Fact]
    public async Task A_follow_up_after_plain_chat_goes_to_the_picker_and_on_from_the_data()
    {
        var conversation = Conversation.Start("siapa yang cuti kemarin?", T0);
        conversation.AddAssistantMessage("Rina cuti.", DefaultModel, ReplyStats, T0, answerSource: AttendanceFile.Id);
        conversation.AddUserMessage("terima kasih", T0);
        conversation.AddAssistantMessage("Sama-sama!", DefaultModel, ReplyStats, T0, answerSource: BuiltInSources.Chat);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Rounds(Picked("absensi"), Reply("siapa yang sakit kemarin?"), Reply("Budi."));

        await CollectAsync(await StartAsync(model, "kalau yang sakit?", conversationId: conversation.Id));

        Assert.EndsWith("User: siapa yang cuti kemarin?\n\nLast message: kalau yang sakit?", model.Requests[1].Messages[^1].Content, StringComparison.Ordinal);
        Assert.Equal("siapa yang sakit kemarin?", model.Requests[2].Messages[^1].Content);
    }

    // --- A source chosen by the request ---

    [Theory]
    [InlineData("chat", "Biasa")]
    [InlineData("documents", "Dokumen")]
    [InlineData("attendance", "Absensi")]
    [InlineData("employees", "Karyawan")]
    public async Task A_source_named_in_the_request_is_used_without_a_picker_round(string source, string label)
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Jawaban.");

        var updates = await CollectAsync(await StartAsync(model, "halo", source: source));

        Assert.Equal(new ReplySourceChosen(new SourceId(source), AnswerSourceChosenBy.Request, label), updates[0]);
        Assert.Null(Assert.Single(model.Requests).Choice);
        Assert.Equal(new SourceId(source), SavedReply().AnswerSource);
        Assert.Equal(ReplyStats, SavedReply().Stats);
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

        Assert.Equal("source", outcome.Refused.Field);
        Assert.Equal(0, _conversations.SaveCount);
        Assert.Empty(model.Requests);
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

    private async Task<ChatTurns.ChatReply> StartAsync(
        ScriptedChatModel model, string message, string? source = null, Guid? conversationId = null) =>
        (await SendAsync(model, message, source, conversationId)).Reply;

    private async Task<ChatTurns.ChatTurn> SendAsync(
        ScriptedChatModel model, string message, string? source = null, Guid? conversationId = null)
    {
        var handler = new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            new KnowledgeSender(_documents, _embedder, _index, new KnowledgeOptions()),
            AttendanceTools.Empty(),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions
            {
                DefaultModel = DefaultModel,
                AllowedModels = [DefaultModel],
                SystemPrompt = SystemPrompt,
                ContextWindowTokens = 4096,
                ReplyTokenReserve = 1024,
                MaxMessageLength = 100,
            },
            _clock);

        return await handler.StartAsync(new SendChatMessageCommand(conversationId, message, null, source), Ct);
    }

    private Message SavedReply() => _conversations.Conversations.Single().Messages[^1];

    private static async Task<List<ReplyUpdate>> CollectAsync(ChatTurns.ChatReply reply)
    {
        var updates = new List<ReplyUpdate>();
        await foreach (var update in reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
