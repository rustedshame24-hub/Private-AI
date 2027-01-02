using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using PrivateAI.API.Sources;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// The rows of a system in a table, through the real API and PostgreSQL, with the attendance file of customers/demo: the user sees every
/// row, and they are in neither the database nor the log. The people are fictional.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class TablesApiTests(PostgresFixture postgres) : IDisposable
{
    private const string ListTool = "data_absensi";
    private const string CountTool = "jumlah_absensi";

    private static readonly GenerationStats Stats = new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));
    private static readonly DateOnly December2 = new(2026, 12, 2);
    private static readonly FixedUser Ani = FixedUser.New();

    private static readonly RestRow[] Days =
    [
        AttendanceDays.Present("K-901", "Wulan Citraningtyas", "Gudang", December2, new(7, 51), new(17, 2)),
        AttendanceDays.Present("K-902", "Yoga Pranowo", "Gudang", December2, new(8, 13), new(17, 4)),
        AttendanceDays.Present("K-903", "Zahra Kusumawati", "Produksi", December2, new(7, 42), new(17, 6)),
        AttendanceDays.Sick("K-904", "Xaverius Handoko", "Produksi", December2),
    ];

    private readonly TestCustomer _customer = new TestCustomer().WithDemoConnector("attendance");
    private readonly LinesWithTheirId _log = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _customer.Dispose();

    [Fact]
    public async Task Every_row_is_sent_with_the_lookup_and_with_the_finished_reply()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(Asks(ListTool, ("dari", "2026-12-02")));
        using var client = api.CreateClient();

        var events = await AskAsync(client, "absensi semua karyawan 2 Desember 2026");

        var sent = events.Single(sse => sse.Name == "toolCall").Data.GetProperty("table");
        Assert.Contains("Wulan Citraningtyas", sent.GetProperty("rows")[0].EnumerateArray().Select(cell => cell.GetString()));
        Assert.Equal((4, 4), (sent.GetProperty("rows").GetArrayLength(), sent.GetProperty("totalRows").GetInt32()));
        Assert.All(sent.GetProperty("rows").EnumerateArray(), row => Assert.Equal(sent.GetProperty("columns").GetArrayLength(), row.GetArrayLength()));
        Assert.Equal(sent.GetRawText(), events.Single(sse => sse.Name == "done").Data.GetProperty("toolCalls")[0].GetProperty("table").GetRawText());
    }

    /// <summary>A reply is the user's own, and a system's rows about other people do not become part of it.</summary>
    [Fact]
    public async Task The_rows_are_not_in_the_conversation_the_database_or_the_log()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(Asks(ListTool, ("dari", "2026-12-02")));
        using var client = api.CreateClient();
        _log.Clear();

        var id = Id(await AskAsync(client, "absensi semua karyawan 2 Desember 2026"));

        Assert.Equal(JsonValueKind.Null, (await ReplyAsync(client, id)).GetProperty("toolCalls")[0].GetProperty("table").ValueKind);
        var written = (await EveryRowAsync("public")).Concat(await EveryRowAsync("logs")).Concat(_log.Lines.Select(line => line.Message)).ToList();
        Assert.Contains(written, text => text.Contains(id.ToString(), StringComparison.Ordinal));
        foreach (var value in (string[])["Citraningtyas", "Pranowo", "Kusumawati", "Handoko", "K-901", "K-904"])
        {
            Assert.DoesNotContain(written, text => text.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task A_table_of_counts_is_still_there_when_the_conversation_is_opened_again()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(Asks(CountTool, ("dari", "2026-12-02"), ("per", "dept")));
        using var client = api.CreateClient();

        var id = Id(await AskAsync(client, "bikin tabel absensi per departemen 2 Desember 2026"));

        var table = (await ReplyAsync(client, id)).GetProperty("toolCalls")[0].GetProperty("table");
        Assert.Equal(["Departemen text ", "Jumlah number hari", "Persen number %"], table.GetProperty("columns").EnumerateArray()
            .Select(column => $"{column.GetProperty("name").GetString()} {column.GetProperty("kind").GetString()} {column.GetProperty("unit").GetString()}"));
        Assert.Equal(["Gudang|2|50", "Produksi|2|50"], table.GetProperty("rows").EnumerateArray().Select(row => string.Join('|', row.EnumerateArray().Select(cell => cell.GetString()))));
    }

    // --- The rows of an earlier reply ---

    [Fact]
    public async Task The_rows_of_an_earlier_reply_are_looked_up_again_and_not_kept_then_either()
    {
        postgres.SkipIfUnavailable();
        var model = Asks(ListTool, ("dari", "2026-12-02"));
        await using var api = CreateApi(model);
        using var client = api.CreateClient();
        _log.Clear();
        var events = await AskAsync(client, "absensi semua karyawan 2 Desember 2026");
        var reply = await ReplyAsync(client, Id(events));
        Assert.True(reply.GetProperty("toolCalls")[0].GetProperty("canFetchRows").GetBoolean());
        Assert.False(events.Single(sse => sse.Name == "done").Data.GetProperty("toolCalls")[0].GetProperty("canFetchRows").GetBoolean()); // they are there
        var asked = model.Requests.Count;

        using var response = await client.GetAsync(Tables(Id(events), reply), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var latest = Assert.Single((await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("tables").EnumerateArray());
        Assert.Equal((0, JsonValueKind.Null), (latest.GetProperty("toolCall").GetInt32(), latest.GetProperty("problem").ValueKind));
        Assert.Equal(
            events.Single(sse => sse.Name == "toolCall").Data.GetProperty("table").GetRawText(), latest.GetProperty("table").GetRawText());
        Assert.Equal(asked, model.Requests.Count); // the model is not asked
        var written = (await EveryRowAsync("public")).Concat(await EveryRowAsync("logs")).Concat(_log.Lines.Select(line => line.Message));
        Assert.DoesNotContain(written, text => text.Contains("Citraningtyas", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What a colleague was told about people stays theirs, and so does asking for it again.</summary>
    [Fact]
    public async Task Another_user_cannot_have_them_looked_up()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(Asks(ListTool, ("dari", "2026-12-02")), perUser: true);
        using var ani = UserFromHeader.ClientOf(api, Ani);
        using var budi = UserFromHeader.ClientOf(api, Ani.Colleague());
        var id = Id(await AskAsync(ani, "absensi semua karyawan 2 Desember 2026"));
        var tables = Tables(id, await ReplyAsync(ani, id));

        using var refused = await budi.GetAsync(tables, Ct);
        using var unknown = await ani.GetAsync($"/api/conversations/{id}/messages/{Guid.NewGuid()}/tables", Ct);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (refused.StatusCode, unknown.StatusCode));
        Assert.DoesNotContain("Citraningtyas", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await ani.GetAsync(tables, Ct)).StatusCode);
    }

    private static string Tables(Guid conversationId, JsonElement reply) => $"/api/conversations/{conversationId}/messages/{reply.GetProperty("id").GetGuid()}/tables";

    private static ScriptedChatModel Asks(string tool, params (string Name, string Value)[] arguments) => ScriptedChatModel.Rounds(
        [
            new ChatToolCallRequested(new ChatToolCall(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value))),
            new ChatCompleted(Stats),
        ],
        [new ChatTextDelta("Ini datanya."), new ChatCompleted(Stats)]);

    private static async Task<IReadOnlyList<SseEvent>> AskAsync(HttpClient client, string message)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message, source = "attendance" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. Sse.Parse(await response.Content.ReadAsStringAsync(Ct))];
    }

    private static Guid Id(IReadOnlyList<SseEvent> events) => events[0].Data.GetProperty("conversationId").GetGuid();

    private static async Task<JsonElement> ReplyAsync(HttpClient client, Guid conversationId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct)).GetProperty("messages")[1];

    /// <summary>Everything a schema of the database holds, as text. Other tests have rows in it as well, about other people.</summary>
    private async Task<List<string>> EveryRowAsync(string schema)
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(Ct);
        var rows = new List<string>();
        foreach (var table in await ReadAsync(connection, "SELECT quote_ident(tablename) FROM pg_tables WHERE schemaname = @schema", ("schema", schema)))
        {
            rows.AddRange(await ReadAsync(connection, $"SELECT to_jsonb(entry)::text FROM {schema}.{table} AS entry"));
        }

        return rows;
    }

    private static async Task<List<string>> ReadAsync(NpgsqlConnection connection, string sql, params (string Name, string Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var found = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            found.Add(reader.GetString(0));
        }

        return found;
    }

    private ApiTestHost CreateApi(ScriptedChatModel model, bool perUser = false) => new(
        postgres.ConnectionString,
        model,
        new Dictionary<string, string?> { ["Customer:Folder"] = _customer.Folder, ["Connectors:attendance:Token"] = "an-hr-key-for-tests-only" },
        configureServices: services =>
        {
            // It would ask the systems before the question does.
            services.Remove(services.Single(service => service.ImplementationType == typeof(ConnectorStartup)));
            services.Replace(ServiceDescriptor.Singleton<IRestRowFeed>(new FixedRowFeed { Days = Days }));
            services.AddSingleton<ILoggerProvider>(_log);
            if (perUser)
            {
                services.AddSingleton<IStartupFilter, UserFromHeader>();
            }
        });
}
