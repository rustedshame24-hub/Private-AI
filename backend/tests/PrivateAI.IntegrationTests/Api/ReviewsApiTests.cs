using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>The answers that went wrong (design R4, section 8), from the question to the decision, through the real API and PostgreSQL.</summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ReviewsApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly GenerationStats Stats = new(promptTokens: 12, completionTokens: 2, duration: TimeSpan.FromSeconds(1));

    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task An_answer_rated_wrong_is_looked_at_and_leaves_the_list_when_it_is_decided()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(_database!, ScriptedChatModel.Replying(Stats, "12 hari."));
        using var client = api.CreateClient();
        var events = await AskAsync(client, "Berapa hari cuti?");
        var conversation = events[0].Data.GetProperty("conversationId").GetGuid();
        var question = events[0].Data.GetProperty("userMessageId").GetGuid();
        var reply = events[^1].Data.GetProperty("id").GetGuid();
        Assert.Empty(await ListAsync(client));

        await RateWrongAsync(client, conversation, reply, "14 hari.");

        var item = Assert.Single(await ListAsync(client, "?reason=ratedWrong&limit=5"));
        Assert.Equal(
            (question, conversation, reply, "Berapa hari cuti?", "chat"),
            (item.GetProperty("questionId").GetGuid(), item.GetProperty("conversationId").GetGuid(), item.GetProperty("replyId").GetGuid(), item.GetProperty("question").GetString(), item.GetProperty("source").GetString()));
        Assert.Equal(["ratedWrong"], item.GetProperty("reasons").EnumerateArray().Select(reason => reason.GetString()));
        Assert.Empty(await ListAsync(client, "?reason=noAnswer"));

        var trace = (await client.GetFromJsonAsync<JsonElement>($"/api/reviews/{question}", Ct)).GetProperty("trace");
        Assert.Equal(("answered", "request"), (trace.GetProperty("outcome").GetString(), trace.GetProperty("chosenBy").GetString()));
        Assert.Equal("answer", trace.GetProperty("steps").EnumerateArray().Last().GetProperty("kind").GetString());

        using var decided = await DecideAsync(client, question, "done");
        Assert.Equal(HttpStatusCode.NoContent, decided.StatusCode);
        Assert.Empty(await ListAsync(client));

        await RateWrongAsync(client, conversation, reply, "14 hari sejak 2026.");
        Assert.Single(await ListAsync(client));
    }

    [Fact]
    public async Task A_question_that_failed_is_on_the_list_with_its_cause()
    {
        postgres.SkipIfUnavailable();
        var down = new ChatModelException(ChatModelError.Unavailable, "Simulated failure.");
        await using var api = new ApiTestHost(_database!, ScriptedChatModel.Failing(down));
        using var client = api.CreateClient();
        using (await client.PostAsJsonAsync("/api/chat", new { message = "Halo", source = "chat" }, Ct))
        {
        }

        var item = Assert.Single(await ListAsync(client));

        Assert.Equal(JsonValueKind.Null, item.GetProperty("replyId").ValueKind);
        Assert.Equal(["noAnswer"], item.GetProperty("reasons").EnumerateArray().Select(reason => reason.GetString()));
        var trace = (await client.GetFromJsonAsync<JsonElement>($"/api/reviews/{item.GetProperty("questionId").GetGuid()}", Ct)).GetProperty("trace");
        Assert.Equal(("failed", "Unavailable"), (trace.GetProperty("outcome").GetString(), trace.GetProperty("failure").GetString()));
    }

    [Fact]
    public async Task What_cannot_be_looked_at_or_decided_is_refused_and_says_why()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(_database!, ScriptedChatModel.Replying(Stats, "12 hari."));
        using var client = api.CreateClient();
        var question = (await AskAsync(client, "Berapa hari cuti?"))[0].Data.GetProperty("userMessageId").GetGuid();

        using var unknownReason = await client.GetAsync("/api/reviews?reason=salah", Ct);
        using var nothingWrong = await client.GetAsync($"/api/reviews/{question}", Ct);
        using var decidedAnyway = await DecideAsync(client, question, "done");
        using var unknownDecision = await DecideAsync(client, question, "selesai");

        Assert.Equal(
            [HttpStatusCode.BadRequest, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.BadRequest],
            [unknownReason.StatusCode, nothingWrong.StatusCode, decidedAnyway.StatusCode, unknownDecision.StatusCode]);
        Assert.Equal("NothingToReview", (await nothingWrong.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    private static async Task<List<SseEvent>> AskAsync(HttpClient client, string message)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message, source = "chat" }, Ct);
        return [.. Sse.Parse(await response.Content.ReadAsStringAsync(Ct))];
    }

    private static async Task RateWrongAsync(HttpClient client, Guid conversation, Guid reply, string correction)
    {
        using var rated = await client.PutAsJsonAsync($"/api/conversations/{conversation}/messages/{reply}/rating", new { verdict = "wrong", correction }, Ct);
        Assert.Equal(HttpStatusCode.OK, rated.StatusCode);
    }

    private static Task<HttpResponseMessage> DecideAsync(HttpClient client, Guid question, string decision) =>
        client.PutAsJsonAsync($"/api/reviews/{question}/decision", new { decision }, Ct);

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string query = "") =>
        [.. (await client.GetFromJsonAsync<JsonElement>($"/api/reviews{query}", Ct)).GetProperty("items").EnumerateArray()];
}
