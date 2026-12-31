using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>A test question from the answer it is made of to its deletion (design R4, section 9), through the real API and PostgreSQL.</summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class TestQuestionsApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Path = "/api/test-questions";

    private static readonly GenerationStats Stats = new(promptTokens: 12, completionTokens: 2, duration: TimeSpan.FromSeconds(1));

    private static readonly string[] MustSay = ["14 hari/empat belas hari"];
    private static readonly string[] MustNotSay = ["12 hari"];

    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_test_question_stays_when_its_conversation_is_deleted_and_is_deleted_by_itself()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(_database!, ScriptedChatModel.Replying(Stats, "12 hari."));
        using var client = api.CreateClient();
        var (conversation, question) = await AskAndRateWrongAsync(client);

        using var created = await client.PostAsJsonAsync(
            Path,
            new { questionId = question, question = "Berapa hari cuti tahunan?", before = "Aturan cuti?", source = "documents", mustSay = MustSay, mustNotSay = MustNotSay },
            Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/reviews", Ct)).GetProperty("items").EnumerateArray());

        using var deletedConversation = await client.DeleteAsync($"/api/conversations/{conversation}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deletedConversation.StatusCode);

        var kept = Assert.Single(await ListAsync(client));
        Assert.Equal(
            (id, "Berapa hari cuti tahunan?", "Aturan cuti?", "documents", false),
            (kept.GetProperty("id").GetGuid(), kept.GetProperty("question").GetString(), kept.GetProperty("before").GetString(), kept.GetProperty("source").GetString(), kept.GetProperty("mustBeNotFound").GetBoolean()));
        Assert.Equal(MustSay, kept.GetProperty("mustSay").EnumerateArray().Select(words => words.GetString()));
        Assert.Equal(MustNotSay, kept.GetProperty("mustNotSay").EnumerateArray().Select(words => words.GetString()));

        using var deleted = await client.DeleteAsync($"{Path}/{id}", Ct);
        using var deletedAgain = await client.DeleteAsync($"{Path}/{id}", Ct);
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NotFound), (deleted.StatusCode, deletedAgain.StatusCode));
        Assert.Empty(await ListAsync(client));
    }

    [Fact]
    public async Task What_cannot_be_a_test_question_is_refused_and_the_answer_stays_on_the_list()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(_database!, ScriptedChatModel.Replying(Stats, "12 hari."));
        using var client = api.CreateClient();
        var (_, question) = await AskAndRateWrongAsync(client);

        using var blank = await client.PostAsJsonAsync(Path, new { questionId = question, question = " ", source = "chat" }, Ct);
        using var unknown = await client.PostAsJsonAsync(Path, new { questionId = Guid.CreateVersion7(), question = "Cuti?", source = "chat" }, Ct);
        using var decidedOnly = await client.PutAsJsonAsync($"/api/reviews/{question}/decision", new { decision = "becameTest" }, Ct);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.NotFound, HttpStatusCode.BadRequest), (blank.StatusCode, unknown.StatusCode, decidedOnly.StatusCode));
        Assert.Empty(await ListAsync(client));
        Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/reviews", Ct)).GetProperty("items").EnumerateArray());
    }

    private static async Task<(Guid Conversation, Guid Question)> AskAndRateWrongAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Berapa hari cuti?", source = "chat" }, Ct);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct)).ToList();
        var conversation = events[0].Data.GetProperty("conversationId").GetGuid();
        using var rated = await client.PutAsJsonAsync(
            $"/api/conversations/{conversation}/messages/{events[^1].Data.GetProperty("id").GetGuid()}/rating", new { verdict = "wrong" }, Ct);
        Assert.Equal(HttpStatusCode.OK, rated.StatusCode);
        return (conversation, events[0].Data.GetProperty("userMessageId").GetGuid());
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<JsonElement>(Path, Ct)).EnumerateArray()];
}
