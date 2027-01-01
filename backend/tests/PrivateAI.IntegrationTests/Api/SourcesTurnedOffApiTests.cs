using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// A customer that turned Absensi and Karyawan off in customer.json, over HTTP: as if both did not exist, except for the
/// names of answers given before.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class SourcesTurnedOffApiTests(PostgresFixture postgres) : IDisposable
{
    private static readonly GenerationStats Stats = new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));

    // Without a token for the connectors: one that is off needs none.
    private readonly TestCustomer _customer = new TestCustomer()
        .WithDemoConnector("attendance")
        .WithDemoConnector("employees")
        .With("\"documents\": {", "\"attendance\": { \"enabled\": false }, \"employees\": { \"enabled\": false }, \"documents\": {");

    private readonly FixedRowFeed _system = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _customer.Dispose();

    [Fact]
    public async Task Neither_is_offered_to_the_picker_nor_named_in_plain_chat()
    {
        postgres.SkipIfUnavailable();
        // Its own database: other tests leave ready documents behind, which would be offered.
        var database = (await postgres.CreateIsolatedDatabaseAsync(Ct))!;
        var model = ScriptedChatModel.Rounds(Says("""{"sumber": "biasa"}"""), Says("Halo!"));
        await using var api = Api(model, database);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "kamu bisa apa?" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("done", Sse.Parse(await response.Content.ReadAsStringAsync(Ct))[^1].Name);
        Assert.Equal(["biasa"], model.Requests[0].Choice!.Values);
        Assert.DoesNotContain("- absensi:", model.Requests[0].Messages[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("- karyawan:", model.Requests[0].Messages[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Attendance (absensi)", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Neither_is_in_the_list_of_sources()
    {
        postgres.SkipIfUnavailable();
        await using var api = Api(ScriptedChatModel.Replying(Stats, "-"));
        using var client = api.CreateClient();

        var sources = await client.GetFromJsonAsync<JsonElement>("/api/sources", Ct);

        Assert.Equal(["chat", "documents", "notes", "conversations"], sources.EnumerateArray().Select(source => source.GetProperty("id").GetString()));
    }

    [Theory]
    [InlineData("""{"message":"siapa yang cuti?","source":"attendance"}""")]
    [InlineData("""{"message":"daftar karyawan","source":"employees"}""")]
    public async Task Naming_one_in_a_request_is_refused(string body)
    {
        postgres.SkipIfUnavailable();
        await using var api = Api(ScriptedChatModel.Replying(Stats, "-"));
        using var client = api.CreateClient();
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri("/api/chat", UriKind.Relative), content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Source must be one of: auto, documents, notes, conversations, chat.", problem.GetProperty("errors").GetProperty("source")[0].GetString());
    }

    /// <summary>Not at the start either, and it is no system that is missing.</summary>
    [Fact]
    public async Task A_connector_that_is_off_is_never_asked_nor_reported()
    {
        postgres.SkipIfUnavailable();
        await using var api = Api(ScriptedChatModel.Replying(Stats, "-"));
        using var client = api.CreateClient();

        var connectors = await client.GetFromJsonAsync<JsonElement>("/api/connectors", Ct);
        var health = await api.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(registration => registration.Name == "connectors", Ct);

        Assert.Equal(0, connectors.GetArrayLength());
        Assert.Equal(HealthStatus.Healthy, health.Status);
        Assert.Equal(0, _system.Asked);
    }

    /// <summary>
    /// The answer given while the source was on keeps its name. When the picker's next reply cannot be read, the
    /// conversation goes on in plain chat, as with a connector that was removed.
    /// </summary>
    [Theory]
    [InlineData("attendance", "Absensi")]
    [InlineData("employees", "Karyawan")]
    public async Task A_conversation_from_before_keeps_its_names_and_goes_on_in_plain_chat(string id, string label)
    {
        postgres.SkipIfUnavailable();
        Guid conversation;
        using var on = new TestCustomer().WithDemoConnector("attendance").WithDemoConnector("employees");
        await using (var before = Api(ScriptedChatModel.Replying(Stats, "Siti."), customer: on))
        {
            using var client = before.CreateClient();
            using var response = await client.PostAsJsonAsync("/api/chat", new { message = "siapa?", source = id }, Ct);
            conversation = Sse.Parse(await response.Content.ReadAsStringAsync(Ct))[0].Data.GetProperty("conversationId").GetGuid();
        }

        await using var api = Api(ScriptedChatModel.Rounds(Says("bukan json"), Says("Halo!")));
        using var after = api.CreateClient();
        using var reply = await after.PostAsJsonAsync("/api/chat", new { conversationId = conversation, message = "lanjut" }, Ct);
        var source = Sse.Parse(await reply.Content.ReadAsStringAsync(Ct)).Single(sse => sse.Name == "source").Data;
        var messages = (await after.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversation}", Ct)).GetProperty("messages");

        Assert.Equal(("chat", "fallback"), (source.GetProperty("source").GetString(), source.GetProperty("chosenBy").GetString()));
        Assert.Equal((id, label), (messages[1].GetProperty("answerSource").GetString(), messages[1].GetProperty("answerSourceLabel").GetString()));
    }

    /// <summary>Only the name the user reads; the id in the API and in the database stays.</summary>
    [Fact]
    public async Task The_customer_may_name_a_source_differently()
    {
        postgres.SkipIfUnavailable();
        _customer.With("\"Biasa\"", "\"Obrolan\"");
        await using var api = Api(ScriptedChatModel.Replying(Stats, "Halo!"));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "halo", source = "chat" }, Ct);

        var source = Sse.Parse(await response.Content.ReadAsStringAsync(Ct)).Single(sse => sse.Name == "source").Data;
        Assert.Equal(("chat", "Obrolan"), (source.GetProperty("source").GetString(), source.GetProperty("label").GetString()));
    }

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    /// <param name="customer">Another customer than the one with both turned off; its connectors then have their tokens.</param>
    private ApiTestHost Api(ScriptedChatModel model, string? database = null, TestCustomer? customer = null) => new(
        database ?? postgres.ConnectionString,
        model,
        new Dictionary<string, string?>
        {
            ["Customer:Folder"] = (customer ?? _customer).Folder,
            ["Connectors:attendance:Token"] = customer is null ? null : "an-hr-key-for-tests-only",
            ["Connectors:employees:Token"] = customer is null ? null : "an-employees-key-for-tests-only",
        },
        configureServices: services => services.Replace(ServiceDescriptor.Singleton<IRestRowFeed>(_system)));
}
