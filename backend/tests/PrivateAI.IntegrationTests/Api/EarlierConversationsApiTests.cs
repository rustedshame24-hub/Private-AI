using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.Memory.Application;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// Questions about earlier conversations (ADR-0042), through the real API, its background worker, PostgreSQL and Qdrant. Ani and
/// Beni work for the same organisation, Citra for another.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class EarlierConversationsApiTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>, IAsyncLifetime
{
    private const string Said = "Rencanaku cuti ke Bali";
    private const string Question = "dulu kita bahas cuti, rencanaku ke mana?";

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(20);
    private static readonly FixedUser Ani = FixedUser.New();
    private static readonly FixedUser Beni = Ani.Colleague();
    private static readonly FixedUser Citra = FixedUser.New();

    private readonly ScriptedChatModel _model = ScriptedChatModel.Replying(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), "Ke Bali [1].");

    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_answer_refers_to_the_conversation_now_and_when_it_is_read_back()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        var earlier = ConversationOf(await AskAsync(ani, Said, "chat"));
        await WaitUntilFindableAsync(api, earlier);

        var events = await AskAsync(ani, Question, "conversations");

        Assert.Equal(["conversation", "source", "conversations", "delta", "done"], events.Select(sse => sse.Name));
        Assert.Equal(("conversations", "Percakapan lama"), (Text(events[1].Data, "source"), Text(events[1].Data, "label")));
        Assert.Contains(_model.Requests, request => TellsWhatAniSaid(request, Question));
        Assert.Contains(_model.Requests, request => request.Messages[0].Content.Contains($"<excerpts>\n[1] ", StringComparison.Ordinal) && request.Messages[0].Content.Contains($"User: {Said}", StringComparison.Ordinal));
        var saved = (await ani.GetFromJsonAsync<JsonElement>($"/api/conversations/{ConversationOf(events)}", Ct)).GetProperty("messages");
        foreach (var references in new[]
                 {
                     events[2].Data.GetProperty("conversations"), events[4].Data.GetProperty("earlierConversations"), saved[1].GetProperty("earlierConversations"),
                 })
        {
            var reference = Assert.Single(references.EnumerateArray());
            Assert.Equal((1, earlier, Said), (reference.GetProperty("number").GetInt32(), reference.GetProperty("conversationId").GetGuid(), Text(reference, "title")));
            Assert.InRange(reference.GetProperty("at").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow);
        }

        Assert.Equal(JsonValueKind.Null, saved[0].GetProperty("earlierConversations").ValueKind);
    }

    [Fact]
    public async Task Nobody_else_finds_it()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        await WaitUntilFindableAsync(api, ConversationOf(await AskAsync(ani, Said, "chat")));
        string[] questions = [Question, "kemarin kita bahas apa aja?"];

        foreach (var other in new[] { Beni, Citra })
        {
            using var client = UserFromHeader.ClientOf(api, other);
            foreach (var question in questions)
            {
                var done = (await AskAsync(client, question, "conversations"))[^1].Data;
                Assert.DoesNotContain(done.GetProperty("earlierConversations").EnumerateArray(), reference => Text(reference, "title") == Said);
                Assert.DoesNotContain("Bali", Text(done, "content"), StringComparison.Ordinal);
            }
        }

        Assert.DoesNotContain(_model.Requests, request => questions.Any(question => TellsWhatAniSaid(request, question)));
    }

    [Fact]
    public async Task After_it_is_deleted_it_is_not_found_while_a_reply_that_referred_to_it_keeps_its_name()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        var earlier = ConversationOf(await AskAsync(ani, Said, "chat"));
        await WaitUntilFindableAsync(api, earlier);
        var referring = ConversationOf(await AskAsync(ani, Question, "conversations"));

        using var deleted = await ani.DeleteAsync($"/api/conversations/{earlier}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var done = (await AskAsync(ani, Question, "conversations"))[^1].Data;

        Assert.Empty(done.GetProperty("earlierConversations").EnumerateArray());
        Assert.StartsWith("Percakapan tentang itu tidak ditemukan.", Text(done, "content"), StringComparison.Ordinal);
        var kept = (await ani.GetFromJsonAsync<JsonElement>($"/api/conversations/{referring}", Ct)).GetProperty("messages")[1];
        Assert.Equal(Said, Text(Assert.Single(kept.GetProperty("earlierConversations").EnumerateArray()), "title"));
    }

    /// <summary>The first failure ends this reply only: the next one, about something else, is answered.</summary>
    [Fact]
    public async Task Without_qdrant_the_question_ends_with_an_error_and_other_questions_are_answered()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(_database!, _model, configureServices: services => services.AddSingleton<IStartupFilter, UserFromHeader>());
        using var ani = UserFromHeader.ClientOf(api, Ani);
        using var response = await ani.PostAsJsonAsync("/api/chat", new { message = Question, source = "conversations" }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));

        Assert.Equal(["conversation", "source", "error"], events.Select(sse => sse.Name));
        Assert.Equal("Ke Bali [1].", Text((await AskAsync(ani, "Halo", "chat"))[^1].Data, "content"));
    }

    private static string Text(JsonElement json, string property) => json.GetProperty(property).GetString()!;

    private static Guid ConversationOf(IReadOnlyList<SseEvent> events) => events[0].Data.GetProperty("conversationId").GetGuid();

    private static async Task<IReadOnlyList<SseEvent>> AskAsync(HttpClient client, string message, string source)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message, source }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("done", events[^1].Name);
        return events;
    }

    /// <summary>Not "Bali" alone: the model of these tests writes that in every answer, also in the notes of somebody else's conversation.</summary>
    private static bool TellsWhatAniSaid(ChatRequest request, string question) =>
        new[] { Said, question }.All(text => request.Messages.Any(message => message.Content.Contains(text, StringComparison.Ordinal)));

    private static async Task WaitUntilFindableAsync(ApiTestHost api, Guid conversationId)
    {
        var index = api.Services.GetRequiredService<IConversationIndex>();
        var deadline = DateTimeOffset.UtcNow + WaitLimit;
        while (!(await index.ListVersionsAsync(Ct)).ContainsKey(conversationId))
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The conversation could not be found in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }
    }

    private void SkipUnlessServicesRun()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
    }

    private ApiTestHost CreateApi() =>
        new(
            _database!,
            _model,
            new Dictionary<string, string?>(qdrant.Settings($"earlier_{Guid.NewGuid():N}", KeywordEmbedder.Dimensions)) { ["Chat:SummariseAfter"] = "00:00:00" },
            configureServices: services => services.AddSingleton<IStartupFilter, UserFromHeader>(),
            summarises: true);
}
