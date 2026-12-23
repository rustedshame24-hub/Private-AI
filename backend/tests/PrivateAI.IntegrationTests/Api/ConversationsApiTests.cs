using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PrivateAI.Domain.Conversations;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

[Collection(PostgresCollectionDefinition.Name)]
public sealed class ConversationsApiTests(PostgresFixture postgres)
{
    private static readonly GenerationStats Stats =
        new(promptTokens: 20, completionTokens: 2, duration: TimeSpan.FromSeconds(0.5));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_shows_the_most_recently_updated_conversation_first()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var first = await StartConversationAsync(client, "Percakapan pertama");
        var second = await StartConversationAsync(client, "Percakapan kedua");

        var list = await client.GetFromJsonAsync<JsonElement>("/api/conversations?limit=200", Ct);

        // The shared test database holds other tests' data too, so only compare these two.
        var ours = list.EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .Where(id => id == first || id == second);
        Assert.Equal([second, first], ours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public async Task List_limit_outside_1_to_200_returns_400(int limit)
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await client.GetAsync($"/api/conversations?limit={limit}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Deleted_conversation_is_gone()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var id = await StartConversationAsync(client, "Hapus saya");

        using var deleted = await client.DeleteAsync($"/api/conversations/{id}", Ct);
        using var afterDelete = await client.GetAsync($"/api/conversations/{id}", Ct);
        using var deletedAgain = await client.DeleteAsync($"/api/conversations/{id}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
    }

    [Fact]
    public async Task Unknown_conversation_returns_404()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await client.GetAsync($"/api/conversations/{Guid.CreateVersion7()}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Models_lists_the_allowed_models_and_the_default()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        var models = await client.GetFromJsonAsync<JsonElement>("/api/models", Ct);

        Assert.Equal("llama3.1:8b-instruct-q4_K_M", models.GetProperty("defaultModel").GetString());
        Assert.Equal(
            ["llama3.1:8b-instruct-q4_K_M", "llama3.2:3b-instruct-q4_K_M"],
            models.GetProperty("allowedModels").EnumerateArray().Select(model => model.GetString()));
    }

    private ApiTestHost CreateApi() =>
        new(postgres.ConnectionString, ScriptedChatModel.Replying(Stats, "Oke."));

    private static async Task<Guid> StartConversationAsync(HttpClient client, string message)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message }, Ct);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        return events[0].Data.GetProperty("conversationId").GetGuid();
    }
}
