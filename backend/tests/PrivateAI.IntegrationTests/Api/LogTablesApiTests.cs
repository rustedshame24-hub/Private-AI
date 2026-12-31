using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using PrivateAI.API.Sources;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// The tables of the diagnostic log (design R2d, section 4): what a question did can be found by its id, for every kind of
/// source, and nothing in them or in the console log says what was asked or answered.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class LogTablesApiTests(PostgresFixture postgres) : IDisposable
{
    private const string AttendanceTool = "data_absensi";
    private const string GoodsTool = "daftar_barang";
    private const string StockTool = "cek_stok";

    private static readonly GenerationStats Stats = new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));

    private static readonly RemoteTool Stock = ScriptedToolServer.Tool(
        StockTool, "Stock of one item.", """{ "barang": { "type": "string", "description": "The item." } }""", "barang");

    private static readonly RestRow SitiSick = AttendanceDays.Sick("K-002", "Siti Aminah", "Gudang", new DateOnly(2026, 12, 2));

    private readonly TestCustomer _customer = new TestCustomer()
        .WithDemoConnector("attendance")
        .WithConnector("gudang.json", RestConnectorApiTests.ConnectorFile)
        .WithPrompt("gudang-instructions.md", "Look up goods with daftar_barang.")
        .WithPrompt("gudang-help.md", "Goods can be asked by shelf.")
        .WithConnector("toko.json", $$"""
            {
              "id": "toko",
              "type": "mcp",
              "url": "http://toko.test/mcp",
              "source": { "label": "Toko", "about": "Stok barang di toko.", "description": "Stock of goods in the shop." },
              "tools": { "{{StockTool}}": { "sha256": "{{ToolDefinitionHash.Compute(Stock)}}" } }
            }
            """);

    private readonly LinesWithTheirId _log = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _customer.Dispose();

    [Theory]
    [InlineData("gudang", GoodsTool, "rak", "A", "rest", "barang")]
    [InlineData("toko", StockTool, "barang", "kardus", "mcp", StockTool)]
    [InlineData("attendance", AttendanceTool, "dari", "2026-12-02", "rest", "days")]
    public async Task What_a_question_did_is_found_by_its_id(string source, string tool, string argument, string value, string type, string operation)
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(postgres.ConnectionString, Asks(tool, (argument, value)));
        using var client = api.CreateClient();

        var id = await AskAsync(client, source, "kardus di rak A?");

        var run = Assert.Single(await RowsAsync("tool_runs", id, atLeast: 1));
        Assert.Equal((source, tool, "Succeeded"), (Text(run, "source"), Text(run, "tool"), Text(run, "outcome")));
        Assert.Equal([argument], run.GetProperty("arguments").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal("test", Text(run, "configuration_version"));
        Assert.NotEqual(Guid.Empty, run.GetProperty("owner_id").GetGuid());

        var call = (await RowsAsync("connector_calls", id, atLeast: 1))[^1];
        Assert.Equal((source, type, operation, "Answered"), (Text(call, "connector"), Text(call, "type"), Text(call, "operation"), Text(call, "outcome")));
        Assert.Equal(1, call.GetProperty("attempt").GetInt32());
    }

    /// <summary>Names, numbers of people and what they were (sick) are personal data, and a log is read by others than the answer is for.</summary>
    [Fact]
    public async Task Nothing_that_was_asked_or_answered_is_in_the_log()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(
            postgres.ConnectionString,
            Asks(AttendanceTool, ("karyawan", "Siti Aminah"), ("dari", "2026-12-02"), ("status", "bukan sakit"), ("Siti Aminah", "K-002"), ("kota", "Garut")));
        using var client = api.CreateClient();
        _log.Clear();

        var id = await AskAsync(client, "attendance", "Siti Aminah K-002 dari Garut sakit tanggal 2 Desember 2026?");

        List<JsonElement> rows = [.. await RowsAsync("tool_runs", id, atLeast: 1), .. await RowsAsync("connector_calls", id, atLeast: 1)];
        var written = rows.Select(row => row.GetRawText()).Concat(_log.Lines.Select(line => line.Message)).ToList();
        Assert.Contains(written, text => text.Contains("(other)", StringComparison.Ordinal)); // the argument the model made up
        foreach (var value in (string[])["Siti", "Aminah", "K-002", "Garut", "sakit", "Sick", "Gudang"])
        {
            Assert.DoesNotContain(written, text => text.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Unlike the log, the trace is the user's own and may repeat what they wrote. What the system returned is in neither.
    /// </summary>
    [Fact]
    public async Task How_an_answer_was_made_is_found_by_the_same_id_without_what_the_system_returned()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(postgres.ConnectionString, Asks(AttendanceTool, ("dari", "2026-12-02")));
        using var client = api.CreateClient();

        var id = await AskAsync(client, "attendance", "siapa yang tidak masuk tanggal 2 Desember 2026?");

        var trace = Assert.Single(await RowsAsync("answer_traces", id, atLeast: 1, schema: "public", order: "started_at"));
        Assert.Equal(("Answered", "attendance", "Request"), (Text(trace, "outcome"), Text(trace, "source"), Text(trace, "chosen_by")));
        Assert.Equal(["prepare", "chooseTool", "runTool", "answer"], trace.GetProperty("steps").EnumerateArray().Select(step => Text(step, "kind")));
        Assert.Equal("test", Text(trace, "configuration_version"));
        Assert.Matches("^[0-9a-f]{12}$", Text(trace, "prompt_version"));
        Assert.Matches("^[0-9a-f]{12}$", Text(trace, "configuration_fingerprint"));
        Assert.Matches("^([0-9a-f]{12}|unknown)$", Text(trace, "build"));
        foreach (var value in (string[])["Siti", "Aminah", "K-002", "sakit", "Sick", "Gudang"])
        {
            Assert.DoesNotContain(value, trace.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_log_that_cannot_be_saved_does_not_touch_the_answer()
    {
        var database = await postgres.CreateIsolatedDatabaseAsync(Ct);
        postgres.SkipIfUnavailable();
        await ExecuteAsync(database!, "DROP SCHEMA logs CASCADE");
        await using var api = CreateApi(database!, Asks(GoodsTool, ("rak", "A")));
        using var client = api.CreateClient();

        await AskAsync(client, "gudang", "barang di rak A?");

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        while (!_log.Lines.Any(line => line.Message.EndsWith("rows of the diagnostic log could not be saved and are lost", StringComparison.Ordinal)))
        {
            await Task.Delay(20, limit.Token);
        }
    }

    private static string? Text(JsonElement row, string column) => row.GetProperty(column).GetString();

    private static ScriptedChatModel Asks(string tool, params (string Name, string Value)[] arguments) => ScriptedChatModel.Rounds(
        [
            new ChatToolCallRequested(new ChatToolCall(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value))),
            new ChatCompleted(Stats),
        ],
        [new ChatTextDelta("Ini jawabannya."), new ChatCompleted(Stats)]);

    /// <summary>Asks one question, which must be answered.</summary>
    /// <returns>Its id.</returns>
    private static async Task<string> AskAsync(HttpClient client, string source, string message)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message, source }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Ini jawabannya.", Assert.Single(events, sse => sse.Name == "done").Data.GetProperty("content").GetString());
        return Assert.Single(response.Headers.GetValues("X-Trace-Id"));
    }

    /// <summary>The rows of one question; they are saved behind the answer, so this waits for them.</summary>
    private async Task<List<JsonElement>> RowsAsync(string table, string id, int atLeast, string schema = "logs", string order = "id")
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(Ct);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        while (true)
        {
            // The table's name is one of this class's own; a name cannot be a parameter.
            await using var command = new NpgsqlCommand($"SELECT to_jsonb(entry)::text FROM {schema}.{table} AS entry WHERE trace_id = @id ORDER BY {order}", connection);
            command.Parameters.AddWithValue("id", id);
            var rows = new List<JsonElement>();
            await using (var reader = await command.ExecuteReaderAsync(limit.Token))
            {
                while (await reader.ReadAsync(limit.Token))
                {
                    rows.Add(JsonSerializer.Deserialize<JsonElement>(reader.GetString(0)));
                }
            }

            if (rows.Count >= atLeast)
            {
                return rows;
            }

            await Task.Delay(20, limit.Token);
        }
    }

    private static async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private ApiTestHost CreateApi(string database, ScriptedChatModel model) => new(
        database,
        model,
        new Dictionary<string, string?>
        {
            ["Customer:Folder"] = _customer.Folder,
            ["Connectors:attendance:Token"] = "an-hr-key-for-tests-only",
            ["Connectors:gudang:Token"] = "a-gudang-key-for-tests-only",
            ["Connectors:toko:Token"] = "a-toko-token-for-tests-only",
        },
        configureServices: services =>
        {
            // It would ask the systems before the question does.
            services.Remove(services.Single(service => service.ImplementationType == typeof(ConnectorStartup)));
            services.Replace(ServiceDescriptor.Singleton<IRestRowFeed>(
                new FixedRowFeed(new RestRow(new Dictionary<string, object> { ["kode"] = "B-01", ["nama"] = "Kardus", ["rak"] = "A" })) { Path = "api/barang", Days = [SitiSick] }));
            services.Replace(ServiceDescriptor.Singleton<IRemoteToolServerFactory>(
                new ScriptedToolServer([Stock], new RemoteToolResult("""{"rows":[{"stok":40}]}""", null, IsError: false))));
            services.AddSingleton<ILoggerProvider>(_log);
        });
}
