using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;
using PrivateAI.Infrastructure.Persistence;
using PrivateAI.IntegrationTests.Persistence;

namespace PrivateAI.IntegrationTests.Api;

[Collection(PostgresCollectionDefinition.Name)]
public sealed class ChatApiTests(PostgresFixture postgres)
{
    private const string DefaultModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly GenerationStats Stats =
        new(promptTokens: 20, completionTokens: 2, duration: TimeSpan.FromSeconds(0.5));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Api_tests_use_the_throwaway_database_not_the_real_chat_history()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Replying(Stats, "x"));

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();

        Assert.Equal(postgres.ConnectionString, db.Database.GetConnectionString());
    }

    [Fact]
    public async Task New_message_streams_the_reply_and_the_conversation_can_be_read_back()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Replying(Stats, "Hal", "o!"));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "delta", "delta", "done"], events.Select(sse => sse.Name));
        var conversationId = events[0].Data.GetProperty("conversationId").GetGuid();
        Assert.Equal("Hal", events[1].Data.GetProperty("text").GetString());
        Assert.Equal("Halo!", events[3].Data.GetProperty("content").GetString());
        Assert.Equal(DefaultModel, events[3].Data.GetProperty("model").GetString());
        Assert.Equal(2, events[3].Data.GetProperty("stats").GetProperty("completionTokens").GetInt32());
        Assert.Equal(JsonValueKind.Null, events[3].Data.GetProperty("sources").ValueKind); // documents not searched

        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        Assert.Equal("Halo", conversation.GetProperty("title").GetString());
        (string?, string?)[] expected = [("user", "Halo"), ("assistant", "Halo!")];
        Assert.Equal(expected, Messages(conversation));
    }

    [Fact]
    public async Task Follow_up_message_continues_the_same_conversation_with_its_history()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(Stats, "Oke.");
        await using var api = new ApiTestHost(postgres.ConnectionString, model);
        using var client = api.CreateClient();

        var conversationId = await StartConversationAsync(client, "Nama saya Budi.");
        using var followUp = await client.PostAsJsonAsync(
            "/api/chat", new { conversationId, message = "Siapa nama saya?" }, Ct);
        await followUp.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, followUp.StatusCode);
        // system prompt + question 1 + answer 1 + question 2
        Assert.Equal(4, model.LastRequest!.Messages.Count);
        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        Assert.Equal(4, conversation.GetProperty("messages").GetArrayLength());
    }

    [Fact]
    public async Task Unknown_conversation_returns_404()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Replying(Stats, "x"));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { conversationId = Guid.CreateVersion7(), message = "Halo" }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("""{"message":"   "}""", "message")]
    [InlineData("""{}""", "message")]
    [InlineData("""{"message":"Halo","model":"gpt-4"}""", "model")]
    public async Task Invalid_input_returns_400_naming_the_field(string body, string field)
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Replying(Stats, "x"));
        using var client = api.CreateClient();

        using var response = await client.PostAsync(
            "/api/chat", new StringContent(body, System.Text.Encoding.UTF8, "application/json"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"Expected an error for '{field}'.");
    }

    [Theory]
    [InlineData(ChatModelError.Unavailable, HttpStatusCode.ServiceUnavailable)] // Ollama not running
    [InlineData(ChatModelError.ModelNotFound, HttpStatusCode.ServiceUnavailable)] // model not pulled yet
    [InlineData(ChatModelError.Failed, HttpStatusCode.BadGateway)] // Ollama itself reported an error
    public async Task Model_failure_before_the_first_piece_returns_a_problem_with_the_reason(
        ChatModelError error, HttpStatusCode expectedStatus)
    {
        postgres.SkipIfUnavailable();
        var failure = new ChatModelException(error, $"Simulated {error} failure.");
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Failing(failure));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo" }, Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(error.ToString(), problem.GetProperty("code").GetString());
        Assert.Equal($"Simulated {error} failure.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Failure_in_the_middle_of_a_reply_arrives_as_an_error_event()
    {
        postgres.SkipIfUnavailable();
        var crash = new ChatModelException(ChatModelError.Failed, "Ollama stopped while replying: model runner stopped");
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Failing(crash, "Hal"));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo" }, Ct);

        // The 200 status was already sent with the first piece; the error can only travel inside the stream.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "delta", "error"], events.Select(sse => sse.Name));
        Assert.Equal("Failed", events[2].Data.GetProperty("code").GetString());
    }

    private static async Task<Guid> StartConversationAsync(HttpClient client, string message)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message }, Ct);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        return events[0].Data.GetProperty("conversationId").GetGuid();
    }

    private static IEnumerable<(string?, string?)> Messages(JsonElement conversation) =>
        conversation.GetProperty("messages").EnumerateArray()
            .Select(message => (message.GetProperty("role").GetString(), message.GetProperty("content").GetString()));
}
