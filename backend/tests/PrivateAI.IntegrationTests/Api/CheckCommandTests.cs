using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.API.Checking;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// The <c>check</c> command on the API's own services and PostgreSQL. The system behind the connector ("gudang", made up)
/// and the chat model are scripted. How the command is started is in <see cref="CheckCommandProcessTests"/>.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class CheckCommandTests(PostgresFixture postgres) : IDisposable
{
    private const string TestToken = "a-gudang-token-for-tests-only";
    private const string Data = "ISI-DATA-GUDANG";
    private const string Question = "sisa kardus?";

    private static readonly GenerationStats Stats = new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));

    private static readonly RemoteTool StockTool = ScriptedToolServer.Tool(
        "cek_stok", "Stock of one item.", """{ "barang": { "type": "string", "description": "The item." } }""", "barang");

    private static readonly RemoteTool StockToolWithRack = ScriptedToolServer.Tool(
        "cek_stok",
        "Stock of one item.",
        """{ "barang": { "type": "string", "description": "The item." }, "rak": { "type": "string", "description": "The rack." } }""",
        "barang");

    private static readonly RemoteTool GoodsInTool = ScriptedToolServer.Tool("barang_masuk", "Goods received.", "{}");

    private static readonly RemoteToolResult Found = new(
        Data, JsonSerializer.Deserialize<JsonElement>($$"""{"rows":[{"barang":"{{Data}}"}]}"""), IsError: false);

    private readonly TestCustomer _customer = new();
    private readonly StringWriter _output = new();

    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Report => _output.ToString().ReplaceLineEndings("\n");

    public void Dispose()
    {
        _customer.Dispose();
        _output.Dispose();
    }

    [Fact]
    public async Task A_connector_that_works_passes_without_showing_its_data_or_token()
    {
        postgres.SkipIfUnavailable();
        var server = new ScriptedToolServer([StockTool, GoodsInTool], Found);

        var exitCode = await CheckAsync(server, ScriptedChatModel.Rounds(Picks("gudang"), Calls("cek_stok", "kardus"), Says(Data)), "gudang");

        Assert.Equal(
            """
            Customer Demo, configuration version {version}
              ok       customer folder

            Connector gudang (Gudang) at http://gudang.test/mcp
              ok       connected
              ok       tool cek_stok
              note     tool barang_masuk: Not in the connector file. Add it to 'tools' to use it. sha256: {sha256}

            Test questions for gudang, asked to llama3.1:8b-instruct-q4_K_M
              ok       "sisa kardus?" -> cek_stok (barang: kardus), 1 record(s)

            No problems found.

            """.ReplaceLineEndings("\n").Replace("{sha256}", ToolDefinitionHash.Compute(GoodsInTool), StringComparison.Ordinal)
                .Replace("{version}", TestCustomer.Version, StringComparison.Ordinal),
            Report);
        Assert.Equal(0, exitCode);
        Assert.Equal("kardus", Assert.Single(server.Calls).Arguments["barang"]);
    }

    [Theory]
    [InlineData("biasa", null, "answered from Biasa, expected Gudang")]
    [InlineData("gudang", null, "no tool was called, expected cek_stok")]
    [InlineData("gudang", "barang_masuk", "called barang_masuk, expected cek_stok")]
    [InlineData("gudang", "cek_stok", "cek_stok: barang is 'lakban', expected 'kardus'")]
    public async Task A_test_question_that_is_answered_another_way_is_a_problem(string source, string? tool, string problem)
    {
        postgres.SkipIfUnavailable();
        var secondRound = tool is null ? Says("Halo.") : Calls(tool, "lakban");

        var exitCode = await CheckAsync(
            new ScriptedToolServer([StockTool, GoodsInTool], Found),
            ScriptedChatModel.Rounds(Picks(source), secondRound, Says("Halo.")),
            "gudang");

        Assert.Contains($"  PROBLEM  \"{Question}\": {problem}\n", Report, StringComparison.Ordinal);
        Assert.EndsWith("\n1 problem(s) found.\n", Report, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    /// <summary>The model does so now and then; a check that failed on it would fail at random.</summary>
    [Fact]
    public async Task What_the_model_adds_to_the_expected_arguments_is_a_note()
    {
        postgres.SkipIfUnavailable();
        var call = new ChatToolCall("cek_stok", new Dictionary<string, string> { ["barang"] = "kardus", ["rak"] = "R1", ["sejak"] = "null" });

        var exitCode = await CheckAsync(
            new ScriptedToolServer([StockToolWithRack], Found),
            ScriptedChatModel.Rounds(Picks("gudang"), [new ChatToolCallRequested(call), new ChatCompleted(Stats)], Says("Ada.")),
            "gudang",
            StockToolWithRack);

        Assert.Contains(
            $"  ok       \"{Question}\" -> cek_stok (barang: kardus, rak: R1), 1 record(s)\n  note     the model added what the question does not ask for: rak 'R1'\n",
            Report,
            StringComparison.Ordinal);
        Assert.Equal(0, exitCode);
    }

    /// <summary>With the names an administrator sees which arguments the model likes to make up; the call is right without them.</summary>
    [Fact]
    public async Task What_the_code_left_out_is_a_note()
    {
        postgres.SkipIfUnavailable();
        var call = new ChatToolCall("cek_stok", new Dictionary<string, string> { ["barang"] = "kardus", ["rak"] = "R1" });

        var exitCode = await CheckAsync(
            new ScriptedToolServer([StockToolWithRack], Found),
            ScriptedChatModel.Rounds(Picks("gudang"), [new ChatToolCallRequested(call), new ChatCompleted(Stats)], Says("Ada.")),
            "gudang",
            StockToolWithRack,
            words: """, "words": { "rak": "rack" }""");

        Assert.Contains(
            $"  ok       \"{Question}\" -> cek_stok (barang: kardus), 1 record(s)\n  note     left out, as the question does not mention it: rak\n",
            Report,
            StringComparison.Ordinal);
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task A_call_the_system_refuses_is_a_problem_and_its_words_are_not_shown()
    {
        postgres.SkipIfUnavailable();
        var server = new ScriptedToolServer([StockTool], new RemoteToolResult(Data, null, IsError: true));

        var exitCode = await CheckAsync(server, ScriptedChatModel.Rounds(Picks("gudang"), Calls("cek_stok", "kardus"), Says("Maaf.")), "gudang");

        Assert.Contains($"  PROBLEM  \"{Question}\": the call of cek_stok failed. The system refused it, or no word list knows a word of the question.\n", Report, StringComparison.Ordinal);
        Assert.DoesNotContain(Data, Report, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    [Fact]
    public async Task A_model_that_cannot_be_used_is_a_problem_and_not_a_crash()
    {
        postgres.SkipIfUnavailable();
        var down = new ChatModelException(ChatModelError.Unavailable, "The model server is not running.");

        var exitCode = await CheckAsync(new ScriptedToolServer([StockTool], Found), ScriptedChatModel.Failing(down), "gudang");

        Assert.Contains($"  PROBLEM  \"{Question}\" could not be asked: The model server is not running.\n", Report, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    /// <summary>Qdrant is down, so the picker is asked without the closest passage; the question itself can still pass.</summary>
    [Fact]
    public async Task Documents_that_cannot_be_searched_are_a_note()
    {
        postgres.SkipIfUnavailable();
        await UploadReadyDocumentAsync();

        var exitCode = await CheckAsync(
            new ScriptedToolServer([StockTool], Found), ScriptedChatModel.Rounds(Picks("gudang"), Calls("cek_stok", "kardus"), Says("Ada.")), "gudang");

        Assert.Contains("  note     the documents could not be searched, so the source was chosen without them: ", Report, StringComparison.Ordinal);
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task A_refused_token_is_named_and_the_test_questions_are_not_asked()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Rounds(Says("-"));
        var server = new ScriptedToolServer([StockTool], Found) { Failure = RemoteToolServerError.Unauthorized };

        var exitCode = await CheckAsync(server, model, "gudang");

        Assert.Contains("  PROBLEM  not connected: Scripted failure: Unauthorized.\n", Report, StringComparison.Ordinal);
        Assert.Contains("  note     1 test question(s) not asked\n", Report, StringComparison.Ordinal);
        Assert.Empty(model.Requests);
        Assert.Equal(1, exitCode);
    }

    [Fact]
    public async Task A_tool_of_the_file_that_is_not_offered_is_a_problem_with_the_fingerprint_to_pin()
    {
        postgres.SkipIfUnavailable();

        var exitCode = await CheckAsync(new ScriptedToolServer([StockTool], Found), ScriptedChatModel.Rounds(Says("-")), id: null, isPinned: false);

        Assert.Contains("  PROBLEM  tool cek_stok: Not pinned yet.", Report, StringComparison.Ordinal);
        Assert.Contains($"sha256: {ToolDefinitionHash.Compute(StockTool)}\n", Report, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    /// <summary>Without an id the command is quick: it needs no model.</summary>
    [Fact]
    public async Task Without_an_id_every_connector_is_checked_and_no_question_is_asked()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Rounds(Says("-"));

        var exitCode = await CheckAsync(new ScriptedToolServer([StockTool], Found), model, id: null);

        Assert.Contains("  ok       tool cek_stok\n", Report, StringComparison.Ordinal);
        Assert.Contains("  note     1 test question(s) not asked. Ask them with: check gudang\n", Report, StringComparison.Ordinal);
        Assert.Empty(model.Requests);
        Assert.Equal(0, exitCode);
    }

    /// <summary>It works without them, but a user is then asked more often which of two questions they mean.</summary>
    [Fact]
    public async Task A_connector_without_words_for_its_data_is_a_note()
    {
        postgres.SkipIfUnavailable();

        var exitCode = await CheckAsync(new ScriptedToolServer([StockTool], Found), ScriptedChatModel.Rounds(Says("-")), id: null, dataWords: "");

        Assert.Contains("  note     no words for its data in its file (source.dataWords)", Report, StringComparison.Ordinal);
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task An_unknown_id_is_a_problem_that_names_the_connectors()
    {
        postgres.SkipIfUnavailable();

        var exitCode = await CheckAsync(new ScriptedToolServer([StockTool], Found), ScriptedChatModel.Rounds(Says("-")), "gudnag");

        Assert.Contains("  PROBLEM  there is no connector 'gudnag'. The connectors are: gudang\n", Report, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    /// <summary>Nothing reaches a system that is off, so that nothing was checked is said; asked for by id, it is a problem.</summary>
    [Theory]
    [InlineData(null, "note    ", 0)]
    [InlineData("gudang", "PROBLEM ", 1)]
    public async Task A_connector_that_is_turned_off_is_not_reached(string? id, string kind, int expected)
    {
        postgres.SkipIfUnavailable();
        _customer.With("\"documents\": {", "\"gudang\": { \"enabled\": false }, \"documents\": {");
        var (server, model) = (new ScriptedToolServer([StockTool], Found), ScriptedChatModel.Rounds(Says("-")));

        var exitCode = await CheckAsync(server, model, id);

        Assert.Contains($"\nConnector gudang (Gudang)\n  {kind} turned off in customer.json, so it was not checked\n", Report, StringComparison.Ordinal);
        Assert.DoesNotContain("connected", Report, StringComparison.Ordinal);
        Assert.Empty(model.Requests);
        Assert.Equal(expected, exitCode);
    }

    /// <summary>Also when no tool is called: then the reply runs to its end, where it would be saved.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_is_kept_of_a_test_question(bool callsTool)
    {
        postgres.SkipIfUnavailable();
        var model = callsTool
            ? ScriptedChatModel.Rounds(Picks("gudang"), Calls("cek_stok", "kardus"), Says("Ada."))
            : ScriptedChatModel.Rounds(Picks("gudang"), Says("Tidak tahu."));

        await CheckAsync(new ScriptedToolServer([StockTool], Found), model, "gudang");

        Assert.Contains($"\"{Question}\"", Report, StringComparison.Ordinal);
        await using var services = PostgresFixture.BuildServices(await DatabaseAsync());
        await using var scope = services.CreateAsyncScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IConversationReadOnlyRepository>().ListAsync(10, Ct));
    }

    [Theory]
    [InlineData]
    [InlineData("--environment=Testing")]
    [InlineData("--Customer:Folder=check")]
    public void Any_other_start_is_not_a_check(params string[] args) => Assert.Null(CheckCommand.From(args, TextWriter.Null));

    private static IReadOnlyList<ChatStreamUpdate> Picks(string source) => Says($$"""{"sumber": "{{source}}"}""");

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    private static IReadOnlyList<ChatStreamUpdate> Calls(string tool, string item) =>
        [new ChatToolCallRequested(new ChatToolCall(tool, new Dictionary<string, string> { ["barang"] = item })), new ChatCompleted(Stats)];

    /// <summary>One per test: other tests leave ready documents behind, which would be offered to the picker.</summary>
    private async Task<string> DatabaseAsync() => _database ??= (await postgres.CreateIsolatedDatabaseAsync(Ct))!;

    private async Task UploadReadyDocumentAsync()
    {
        await using var services = PostgresFixture.BuildServices(await DatabaseAsync());
        await using var scope = services.CreateAsyncScope();
        var document = KnowledgeDocument.Upload(
            "sop.txt", DocumentKind.PlainText, 10, new string('a', 64), [new DocumentSection(null, "Isi.")], DateTimeOffset.UtcNow);
        document.MarkReady(1, DateTimeOffset.UtcNow);
        scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentRepository>().Add(document);
        await scope.ServiceProvider.GetRequiredService<IKnowledgeUnitOfWork>().SaveChangesAsync(Ct);
    }

    /// <param name="id">The connector to check with its test questions; all without them when <c>null</c>.</param>
    /// <param name="pinned">The tool whose fingerprint the connector file has; <see cref="StockTool"/> when <c>null</c>.</param>
    /// <param name="isPinned">Whether the connector file has a fingerprint at all.</param>
    /// <param name="words">What the tool's settings say after its fingerprint; there is a list "rack" for it.</param>
    /// <param name="dataWords">What the source says after its description.</param>
    private async Task<int> CheckAsync(
        ScriptedToolServer server,
        ScriptedChatModel model,
        string? id,
        RemoteTool? pinned = null,
        bool isPinned = true,
        string words = "",
        string dataWords = """, "dataWords": ["stok"]""")
    {
        _customer.WithConnector("gudang.json", $$"""
            {
              "id": "gudang",
              "type": "mcp",
              "url": "http://gudang.test/mcp",
              "source": { "label": "Gudang", "description": "Stock of goods in the warehouse."{{dataWords}} },
              "words": { "rack": { "label": "rak", "values": { "R1": ["rak depan"] } } },
              "tools": { "cek_stok": {{(isPinned ? $$"""{ "sha256": "{{ToolDefinitionHash.Compute(pinned ?? StockTool)}}"{{words}} }""" : "{}")}} },
              "testQuestions": [ { "question": "{{Question}}", "tool": "cek_stok", "arguments": { "barang": "kardus" } } ]
            }
            """);
        await using var api = new ApiTestHost(
            await DatabaseAsync(),
            model,
            new Dictionary<string, string?> { ["Customer:Folder"] = _customer.Folder, ["Connectors:gudang:Token"] = TestToken },
            configureServices: services => services.Replace(ServiceDescriptor.Singleton<IRemoteToolServerFactory>(server)));
        var customer = CustomerFolder.Load(api.Services.GetRequiredService<IConfiguration>(), _customer.Folder);

        string[] args = id is null ? ["check"] : ["check", id];
        var exitCode = await CheckCommand.From(args, _output)!.RunAsync(api.Services, customer, Ct);

        Assert.DoesNotContain(TestToken, Report, StringComparison.Ordinal);
        return exitCode;
    }
}
