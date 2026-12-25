using System.Security.Cryptography;
using System.Text;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application;

public sealed class AnswerSourcePickerTests
{
    private const string Model = "qwen3:8b";

    private static readonly GenerationStats Stats = new(900, 8, TimeSpan.FromMilliseconds(400));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("""{"sumber": "biasa"}""", AnswerSource.Chat)]
    [InlineData("""{"sumber": "dokumen"}""", AnswerSource.Documents)]
    [InlineData("""{"sumber": "absensi"}""", AnswerSource.Attendance)]
    [InlineData("""{"sumber": "karyawan"}""", AnswerSource.Employees)]
    public async Task Picks_the_source_the_model_names(string reply, AnswerSource expected)
    {
        var model = ScriptedChatModel.Replying(Stats, reply);

        var pick = await Picker(model).PickAsync("siapa yang cuti kemarin?", previous: null, documentsReady: true, Model, Ct);

        Assert.Equal(new AnswerSourcePick(expected, AnswerSourceChosenBy.Picker, Stats), pick);
    }

    [Fact]
    public async Task Asks_without_tools_at_temperature_0_for_one_of_the_sources()
    {
        // Measured at temperature 0, so the same question always gets the same source.
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "absensi"}""");
        var options = Options();

        await Picker(model, options).PickAsync("siapa yang cuti kemarin?", previous: null, documentsReady: true, Model, Ct);

        var request = Assert.Single(model.Requests);
        Assert.Equal(Model, request.Model);
        Assert.Null(request.Tools);
        Assert.Equal(0, request.Temperature);
        Assert.Equal(options.ContextWindowTokens, request.ContextWindowTokens);
        Assert.False(request.Think);
        Assert.Equal("sumber", request.Choice!.Field);
        Assert.Equal(["absensi", "karyawan", "dokumen", "biasa"], request.Choice.Values);
        Assert.Equal(ChatRole.System, request.Messages[0].Role);
    }

    [Fact]
    public async Task Without_documents_ready_the_documents_are_not_offered()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "biasa"}""");

        await Picker(model).PickAsync("berapa hari cuti tahunan?", previous: null, documentsReady: false, Model, Ct);

        var request = Assert.Single(model.Requests);
        Assert.Equal(["absensi", "karyawan", "biasa"], request.Choice!.Values);
        Assert.DoesNotContain("- dokumen:", request.Messages[0].Content, StringComparison.Ordinal);
        Assert.Contains("There are no company documents", request.Messages[0].Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Attendance_that_names_employees_is_still_attendance_with_or_without_documents(bool documentsReady)
    {
        // Measured end to end without a ready document: "Tampilkan grafik batang kehadiran setiap pegawai" and three
        // more attendance questions naming karyawan or pegawai went to karyawan, as the rule that leave and absence
        // on dates is absensi came only with the documents rules.
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "absensi"}""");

        await Picker(model).PickAsync("siapa yang terlambat?", previous: null, documentsReady, Model, Ct);

        var request = Assert.Single(model.Requests);
        Assert.Contains("is absensi even when the message says karyawan or pegawai", request.Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tells_the_model_the_previous_answer_source_with_the_message()
    {
        // Measured: without it, short follow-ups such as "kalau umurnya?" fell to plain chat (A3, 67%).
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "karyawan"}""");

        await Picker(model).PickAsync("yang di QC saja", AnswerSource.Employees, documentsReady: true, Model, Ct);

        Assert.Equal("Previous answer source: karyawan\nMessage: yang di QC saja", Assert.Single(model.Requests).Messages[^1].Content);
    }

    [Fact]
    public async Task A_first_message_has_no_previous_answer_source()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "biasa"}""");

        await Picker(model).PickAsync("halo", previous: null, documentsReady: true, Model, Ct);

        Assert.Equal("Previous answer source: none (first message)\nMessage: halo", Assert.Single(model.Requests).Messages[^1].Content);
    }

    [Fact]
    public async Task A_long_message_is_cut_so_the_instructions_still_fit()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "biasa"}""");
        var message = "ringkas teks ini: " + new string('x', 5000);

        await Picker(model).PickAsync(message, previous: null, documentsReady: true, Model, Ct);

        var sent = Assert.Single(model.Requests).Messages[^1].Content;
        Assert.StartsWith("Previous answer source: none (first message)\nMessage: ringkas teks ini: xxx", sent, StringComparison.Ordinal);
        Assert.True(sent.Length < 1200, $"The message should be cut, but {sent.Length} characters were sent.");
    }

    // --- The closest document passage (step 4c of the design, section 3.9) ---

    [Fact]
    public async Task The_closest_document_passage_is_given_with_the_message()
    {
        // Measured: "Bagaimana cara reset kata sandi akun kantor?" fell to biasa, as the picker only knew the
        // description of the documents, not what they hold.
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "dokumen"}""");
        KnowledgeSearchResult[] passages =
        [
            Passage("reset-kata-sandi.md", "Untuk reset kata sandi akun kantor,\nbuka portal IT.", 0.712),
            Passage("kebijakan-cuti.md", "Cuti tahunan 12 hari.", 0.55),
        ];

        await Picker(model).PickAsync("cara reset password kantor?", previous: null, documentsReady: true, passages, Model, Ct);

        Assert.Equal(
            "Previous answer source: none (first message)\n" +
            "Closest company document: reset-kata-sandi.md (similarity 0.71): \"Untuk reset kata sandi akun kantor, buka portal IT.\"\n" +
            "Message: cara reset password kantor?",
            Assert.Single(model.Requests).Messages[^1].Content);
    }

    [Fact]
    public async Task When_no_passage_is_similar_enough_nothing_is_said_about_the_documents()
    {
        // Measured with llama3.1:8b: a line saying no passage was similar sent "bikin pie" after an attendance answer,
        // and four more attendance and employee questions, to biasa (A2, 5 questions that were right without it).
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "absensi"}""");

        await Picker(model).PickAsync("bikin pie", AnswerSource.Attendance, documentsReady: true, [], Model, Ct);

        Assert.Equal("Previous answer source: absensi\nMessage: bikin pie", Assert.Single(model.Requests).Messages[^1].Content);
    }

    [Fact]
    public async Task A_long_passage_is_cut_so_the_instructions_still_fit()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "dokumen"}""");

        await Picker(model).PickAsync(
            "apa isi SOP ini?", previous: null, documentsReady: true, [Passage("sop.md", new string('x', 3000), 0.6)], Model, Ct);

        var line = Assert.Single(model.Requests).Messages[^1].Content.Split('\n')[1];
        Assert.EndsWith("…\"", line, StringComparison.Ordinal);
        Assert.True(line.Length < 300, $"The passage should be cut, but the line has {line.Length} characters.");
    }

    [Fact]
    public async Task Without_a_search_no_document_line_is_given()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "biasa"}""");

        await Picker(model).PickAsync("halo", previous: null, documentsReady: true, closestPassages: null, Model, Ct);

        Assert.DoesNotContain("Closest company document", Assert.Single(model.Requests).Messages[^1].Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_instructions_explain_the_closest_document_only_when_documents_are_ready(bool documentsReady)
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "biasa"}""");

        await Picker(model).PickAsync("halo", previous: null, documentsReady, Model, Ct);

        Assert.Equal(documentsReady, Assert.Single(model.Requests).Messages[0].Content.Contains("Closest company document", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("absensi")]
    [InlineData("""{"sumber": "gudang"}""")]
    [InlineData("""{"source": "absensi"}""")]
    [InlineData("""{"sumber": 3}""")]
    [InlineData("""["absensi"]""")]
    [InlineData("")]
    public async Task An_unusable_reply_keeps_the_previous_answer_source(string reply)
    {
        var model = ScriptedChatModel.Replying(Stats, reply);

        var pick = await Picker(model).PickAsync("lanjut", AnswerSource.Employees, documentsReady: true, Model, Ct);

        Assert.Equal(new AnswerSourcePick(AnswerSource.Employees, AnswerSourceChosenBy.Fallback, Stats), pick);
    }

    [Fact]
    public async Task An_unusable_reply_to_a_first_message_is_plain_chat()
    {
        var model = ScriptedChatModel.Replying(Stats, "bukan json");

        var pick = await Picker(model).PickAsync("halo", previous: null, documentsReady: true, Model, Ct);

        Assert.Equal(new AnswerSourcePick(AnswerSource.Chat, AnswerSourceChosenBy.Fallback, Stats), pick);
    }

    [Fact]
    public async Task The_documents_named_when_none_are_ready_is_an_unusable_reply()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "dokumen"}""");

        var pick = await Picker(model).PickAsync("berapa hari cuti tahunan?", AnswerSource.Attendance, documentsReady: false, Model, Ct);

        Assert.Equal(new AnswerSourcePick(AnswerSource.Attendance, AnswerSourceChosenBy.Fallback, Stats), pick);
    }

    [Fact]
    public async Task A_model_failure_is_not_hidden_by_the_fallback()
    {
        var model = ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "Ollama is not reachable."));

        var error = await Assert.ThrowsAsync<ChatModelException>(
            () => Picker(model).PickAsync("halo", previous: null, documentsReady: true, Model, Ct));

        Assert.Equal(ChatModelError.Unavailable, error.Error);
    }

    [Theory]
    [InlineData(true, "997ea8564f61cfef5df3d4e2b90743734fa760712dd31fe4989456934f686302")]
    [InlineData(false, "0e0e0e9567e4a7856530c1153b7dba610d4d6f1f684232497b920510f4bcec92")]
    public async Task Without_connectors_the_measured_instructions_are_unchanged(bool documentsReady, string sha256)
    {
        // The picker's accuracy was measured with exactly these instructions (98% on 228 questions). Adding connectors
        // must not change a single character of them when no connector is registered.
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "biasa"}""");

        await Picker(model).PickAsync("halo", previous: null, documentsReady, Model, Ct);

        var instructions = Assert.Single(model.Requests).Messages[0].Content;
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(instructions)));
        Assert.True(sha256 == actual, $"The picker's instructions changed: their SHA-256 is now {actual}.");
    }

    // --- Connectors: systems registered by a connector file ---

    private static readonly ConnectorSource Warehouse = new(
        "gudang", "Gudang", "Stock of goods in the warehouse, goods in and out.", ["stok kardus tinggal berapa?", "barang masuk minggu ini"]);

    [Fact]
    public async Task A_connector_is_one_more_choice_described_by_its_file()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "gudang"}""");

        var pick = await PickerWith(model, Warehouse).PickAsync("stok kardus tinggal berapa?", previous: null, documentsReady: false, Model, Ct);

        Assert.Equal(new AnswerSourcePick(AnswerSource.Connector, AnswerSourceChosenBy.Picker, Stats, "gudang"), pick);
        var request = Assert.Single(model.Requests);
        Assert.Equal(["absensi", "karyawan", "gudang", "biasa"], request.Choice!.Values);
        var instructions = request.Messages[0].Content;
        Assert.Contains("\n- gudang: Stock of goods in the warehouse, goods in and out.\n", instructions, StringComparison.Ordinal);
        Assert.Contains("\n- \"stok kardus tinggal berapa?\" -> gudang\n- \"barang masuk minggu ini\" -> gudang\n", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connector_comes_after_the_documents()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "biasa"}""");

        await PickerWith(model, Warehouse).PickAsync("halo", previous: null, documentsReady: true, Model, Ct);

        var request = Assert.Single(model.Requests);
        Assert.Equal(["absensi", "karyawan", "dokumen", "gudang", "biasa"], request.Choice!.Values);
        var instructions = request.Messages[0].Content;
        Assert.True(
            instructions.IndexOf("\n- dokumen:", StringComparison.Ordinal) < instructions.IndexOf("\n- gudang:", StringComparison.Ordinal),
            "The connector should be described after the documents.");
    }

    [Fact]
    public async Task The_previous_connector_is_named_to_the_picker()
    {
        var model = ScriptedChatModel.Replying(Stats, """{"sumber": "gudang"}""");

        await PickerWith(model, Warehouse).PickAsync(
            new PickerQuestion("kalau lakban?", AnswerSource.Connector, "gudang", DocumentsReady: false, ClosestPassages: null), Model, Ct);

        Assert.Equal("Previous answer source: gudang\nMessage: kalau lakban?", Assert.Single(model.Requests).Messages[^1].Content);
    }

    [Fact]
    public async Task An_unusable_reply_keeps_the_previous_connector()
    {
        var model = ScriptedChatModel.Replying(Stats, "tidak tahu");

        var pick = await PickerWith(model, Warehouse).PickAsync(
            new PickerQuestion("kalau lakban?", AnswerSource.Connector, "gudang", DocumentsReady: false, ClosestPassages: null), Model, Ct);

        Assert.Equal(new AnswerSourcePick(AnswerSource.Connector, AnswerSourceChosenBy.Fallback, Stats, "gudang"), pick);
    }

    [Fact]
    public async Task A_previous_connector_that_is_no_longer_registered_falls_back_to_plain_chat()
    {
        var model = ScriptedChatModel.Replying(Stats, "tidak tahu");

        var pick = await Picker(model).PickAsync(
            new PickerQuestion("kalau lakban?", AnswerSource.Connector, "gudang", DocumentsReady: false, ClosestPassages: null), Model, Ct);

        Assert.Equal(new AnswerSourcePick(AnswerSource.Chat, AnswerSourceChosenBy.Fallback, Stats), pick);
    }

    private static ChatOptions Options() =>
        new() { DefaultModel = Model, AllowedModels = [Model], ModelsWithThinkingOff = [Model], SystemPrompt = "Kamu asisten." };

    private static AnswerSourcePicker Picker(ScriptedChatModel model, ChatOptions? options = null) =>
        new(model, options ?? Options());

    private static AnswerSourcePicker PickerWith(ScriptedChatModel model, params ConnectorSource[] connectors) =>
        new(model, Options(), connectors);

    private static KnowledgeSearchResult Passage(string fileName, string text, double score) =>
        new(Guid.NewGuid(), fileName, PageNumber: null, ChunkIndex: 0, text, score);
}
