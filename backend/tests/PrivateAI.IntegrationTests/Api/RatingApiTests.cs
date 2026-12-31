using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>Saying whether a reply is right (design R4, section 7), through the real API and PostgreSQL.</summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class RatingApiTests(PostgresFixture postgres)
{
    private static readonly GenerationStats Stats = new(promptTokens: 12, completionTokens: 2, duration: TimeSpan.FromSeconds(1));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_rating_is_saved_changed_and_taken_back()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var (conversation, reply) = await AskAsync(client);
        Assert.Equal(JsonValueKind.Null, (await SavedRatingAsync(client, conversation)).ValueKind);

        using var wrong = await client.PutAsJsonAsync(PathOf(conversation, reply), new { verdict = "wrong" }, Ct);
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Equal(("wrong", null, null), Read(await SavedRatingAsync(client, conversation)));

        using var explained = await client.PutAsJsonAsync(
            PathOf(conversation, reply), new { verdict = "wrong", reason = "wrongData", correction = "14 hari." }, Ct);
        Assert.Equal(("wrong", "wrongData", "14 hari."), Read(await explained.Content.ReadFromJsonAsync<JsonElement>(Ct)));
        Assert.Equal(("wrong", "wrongData", "14 hari."), Read(await SavedRatingAsync(client, conversation)));

        using var right = await client.PutAsJsonAsync(PathOf(conversation, reply), new { verdict = "right" }, Ct);
        Assert.Equal(("right", null, null), Read(await SavedRatingAsync(client, conversation)));

        using var takenBack = await client.DeleteAsync(PathOf(conversation, reply), Ct);
        using var again = await client.DeleteAsync(PathOf(conversation, reply), Ct);
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NoContent], [takenBack.StatusCode, again.StatusCode]);
        Assert.Equal(JsonValueKind.Null, (await SavedRatingAsync(client, conversation)).ValueKind);
    }

    [Fact]
    public async Task What_cannot_be_rated_is_refused_and_says_why()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var (conversation, reply) = await AskAsync(client);
        var question = (await MessagesAsync(client, conversation))[0].GetProperty("id").GetGuid();

        using var unknownWord = await client.PutAsJsonAsync(PathOf(conversation, reply), new { verdict = "Benar" }, Ct);
        using var unknownMessage = await client.PutAsJsonAsync(PathOf(conversation, Guid.CreateVersion7()), new { verdict = "right" }, Ct);
        using var unknownConversation = await client.PutAsJsonAsync(PathOf(Guid.CreateVersion7(), reply), new { verdict = "right" }, Ct);
        using var ownQuestion = await client.PutAsJsonAsync(PathOf(conversation, question), new { verdict = "right" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, unknownWord.StatusCode);
        Assert.True((await unknownWord.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty("verdict", out _));
        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound], [unknownMessage.StatusCode, unknownConversation.StatusCode]);
        Assert.Equal(HttpStatusCode.Conflict, ownQuestion.StatusCode);
        Assert.Equal("NotAnAnswer", (await ownQuestion.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    /// <summary>They are different columns of different rows, so neither may undo or refuse the other.</summary>
    [Fact]
    public async Task An_older_reply_can_be_rated_while_the_next_one_is_written()
    {
        postgres.SkipIfUnavailable();
        var model = new WaitingModel();
        await using var api = new ApiTestHost(postgres.ConnectionString, model);
        using var client = api.CreateClient();
        model.MayFinish.SetResult();
        var (conversation, reply) = await AskAsync(client);

        model.MayFinish = new TaskCompletionSource();
        var next = client.PostAsJsonAsync("/api/chat", new { conversationId = conversation, message = "Lanjut", source = "chat" }, Ct);
        await model.Started.Task.WaitAsync(Ct);
        using var rated = await client.PutAsJsonAsync(PathOf(conversation, reply), new { verdict = "right" }, Ct);
        model.MayFinish.SetResult();
        using var response = await next;

        Assert.Equal(HttpStatusCode.OK, rated.StatusCode);
        Assert.Equal("done", Sse.Parse(await response.Content.ReadAsStringAsync(Ct))[^1].Name);
        var messages = await MessagesAsync(client, conversation);
        Assert.Equal(4, messages.Count);
        Assert.Equal(("right", null, null), Read(messages[1].GetProperty("rating")));
    }

    private ApiTestHost CreateApi() => new(postgres.ConnectionString, ScriptedChatModel.Replying(Stats, "12 hari."));

    private static string PathOf(Guid conversation, Guid message) => $"/api/conversations/{conversation}/messages/{message}/rating";

    private static (string?, string?, string?) Read(JsonElement rating) =>
        (rating.GetProperty("verdict").GetString(), rating.GetProperty("reason").GetString(), rating.GetProperty("correction").GetString());

    private static async Task<JsonElement> SavedRatingAsync(HttpClient client, Guid conversation) =>
        (await MessagesAsync(client, conversation))[1].GetProperty("rating");

    private static async Task<List<JsonElement>> MessagesAsync(HttpClient client, Guid conversation) =>
        [.. (await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversation}", Ct)).GetProperty("messages").EnumerateArray()];

    private static async Task<(Guid Conversation, Guid Reply)> AskAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Berapa hari cuti?", source = "chat" }, Ct);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("done", events[^1].Name);
        Assert.Equal(JsonValueKind.Null, events[^1].Data.GetProperty("rating").ValueKind);
        return (events[0].Data.GetProperty("conversationId").GetGuid(), events[^1].Data.GetProperty("id").GetGuid());
    }

    /// <summary>Starts a reply and finishes it when the test says so.</summary>
    private sealed class WaitingModel : IChatModel
    {
        public TaskCompletionSource MayFinish { get; set; } = new();

        public TaskCompletionSource Started { get; private set; } = new();

        public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(
            ChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new ChatTextDelta("Baik");
            if (MayFinish.Task.IsCompleted)
            {
                Started = new TaskCompletionSource();
            }
            else
            {
                Started.TrySetResult();
            }

            await MayFinish.Task.WaitAsync(cancellationToken);
            yield return new ChatCompleted(Stats);
        }
    }
}
