using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// What a user wants to be remembered (design R5, section 7), through the real API and PostgreSQL. Ani and Beni work for the same
/// organisation, Citra for another.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class MemoriesApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Path = "/api/memories";

    private static readonly FixedUser Ani = FixedUser.New();
    private static readonly FixedUser Beni = Ani.Colleague();
    private static readonly FixedUser Citra = FixedUser.New();

    private readonly ScriptedChatModel _model = ScriptedChatModel.Replying(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), "Baik.");

    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_note_is_kept_changed_and_forgotten()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        var earlier = await SaveAsync(ani, new { text = "cuti tahunan aku ambil Juli", validUntil = "2099-07-31" });
        var saved = await SaveAsync(ani, new { text = "cuti tahunan aku pindah ke Agustus" });

        Assert.Equal(JsonValueKind.Null, earlier.GetProperty("mayReplace").ValueKind);
        Assert.Equal(IdOf(earlier), saved.GetProperty("mayReplace").GetProperty("id").GetGuid());
        var listed = await ListAsync(ani);
        Assert.Equal(["cuti tahunan aku pindah ke Agustus", "cuti tahunan aku ambil Juli"], listed.Select(note => Text(note, "text")));
        Assert.Equal(("context", "2099-07-31", false), (Text(listed[1], "kind"), Text(listed[1], "validUntil"), listed[1].GetProperty("isOver").GetBoolean()));

        using var changed = await ani.PutAsJsonAsync($"{Path}/{IdOf(saved)}", new { text = "jawab singkat", kind = "preference" }, Ct);
        Assert.Equal("preference", Text(await changed.Content.ReadFromJsonAsync<JsonElement>(Ct), "kind"));
        using var refused = await ani.PutAsJsonAsync($"{Path}/{IdOf(saved)}", new { text = "password: rahasia", kind = "preference" }, Ct);
        using var deleted = await ani.DeleteAsync($"{Path}/{IdOf(saved)}", Ct);
        using var deletedAgain = await ani.DeleteAsync($"{Path}/{IdOf(saved)}", Ct);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.NoContent, HttpStatusCode.NotFound), (refused.StatusCode, deleted.StatusCode, deletedAgain.StatusCode));
        Assert.Equal(IdOf(earlier), Assert.Single(await ListAsync(ani)).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Nobody_else_sees_changes_or_forgets_it()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        var id = IdOf(await SaveAsync(ani, new { text = "cuti tahunan aku ambil Juli" }));
        var conversation = await AskAsync(ani);

        foreach (var other in new[] { Beni, Citra })
        {
            using var client = UserFromHeader.ClientOf(api, other);
            Assert.Empty(await ListAsync(client));
            using var changed = await client.PutAsJsonAsync($"{Path}/{id}", new { text = "apa saja", kind = "context" }, Ct);
            using var deleted = await client.DeleteAsync($"{Path}/{id}", Ct);
            using var attached = await client.PostAsJsonAsync(Path, new { text = "aku alergi kacang", conversationId = conversation }, Ct);
            using var deletedAll = await client.DeleteAsync(Path, Ct);
            using var turnedOff = await client.PutAsJsonAsync($"{Path}/settings", new { isOn = false }, Ct);
            Assert.Equal(
                [HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.BadRequest, HttpStatusCode.NoContent, HttpStatusCode.NoContent],
                [changed.StatusCode, deleted.StatusCode, attached.StatusCode, deletedAll.StatusCode, turnedOff.StatusCode]);

            // A note like hers does not tell them that she has one.
            Assert.Equal(JsonValueKind.Null, (await SaveAsync(client, new { text = "cuti tahunan aku pindah ke Agustus" })).GetProperty("mayReplace").ValueKind);
        }

        Assert.Equal("cuti tahunan aku ambil Juli", Text(Assert.Single(await ListAsync(ani)), "text"));
        Assert.True((await ani.GetFromJsonAsync<JsonElement>(Path, Ct)).GetProperty("isOn").GetBoolean());
    }

    [Fact]
    public async Task A_note_goes_with_the_conversation_it_was_said_in()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        var conversation = await AskAsync(ani);
        await SaveAsync(ani, new { text = "aku alergi kacang", conversationId = conversation });
        await SaveAsync(ani, new { text = "aku sering lembur" });
        Assert.Equal("Halo", Text((await ListAsync(ani))[1], "conversationTitle"));

        using var deleted = await ani.DeleteAsync($"/api/conversations/{conversation}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal("aku sering lembur", Text(Assert.Single(await ListAsync(ani)), "text"));
    }

    [Fact]
    public async Task Turning_it_off_and_on_deletes_nothing_and_forgetting_everything_does()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        await SaveAsync(ani, new { text = "aku alergi kacang" });

        foreach (var isOn in new[] { false, true, false })
        {
            using var turned = await ani.PutAsJsonAsync($"{Path}/settings", new { isOn }, Ct);
            Assert.Equal(HttpStatusCode.NoContent, turned.StatusCode);
            Assert.Equal(isOn, (await ani.GetFromJsonAsync<JsonElement>(Path, Ct)).GetProperty("isOn").GetBoolean());
        }

        Assert.Single(await ListAsync(ani));
        using var deletedAll = await ani.DeleteAsync(Path, Ct);
        Assert.Empty(await ListAsync(ani));
    }

    /// <summary>From "ingat ini" in one conversation to a reply in another, and what the page needs for both.</summary>
    [Fact]
    public async Task What_is_said_in_one_conversation_is_read_in_another_of_the_same_user()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);

        var told = await ChatAsync(ani, "Ingat ini: cuti tahunan aku ambil Juli", source: "auto");
        var note = Assert.Single(await ListAsync(ani)).GetProperty("id").GetGuid();

        Assert.Empty(_model.Requests);
        Assert.Equal(["conversation", "source", "notes", "delta", "done"], told.Select(sse => sse.Name));
        Assert.Equal(("notes", "Ingatan"), (Text(told[1].Data, "source"), Text(told[1].Data, "label")));
        Assert.Equal((0, note), (told[2].Data.GetProperty("read").GetArrayLength(), told[2].Data.GetProperty("saved").GetGuid()));
        var rating = $"/api/conversations/{told[0].Data.GetProperty("conversationId").GetGuid()}/messages/{Text(told[^1].Data, "id")}/rating";
        using var rated = await ani.PutAsJsonAsync(rating, new { verdict = "right" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, rated.StatusCode);

        var asked = await ChatAsync(ani, "ide liburan buat cuti dong", source: "chat");

        Assert.Equal(["conversation", "source", "notes", "delta", "done"], asked.Select(sse => sse.Name));
        Assert.Contains("cuti tahunan aku ambil Juli", Assert.Single(_model.Requests).Messages[0].Content, StringComparison.Ordinal);
        var conversation = asked[0].Data.GetProperty("conversationId").GetGuid();
        var readBack = (await ani.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversation}", Ct)).GetProperty("messages");
        Assert.Equal(JsonValueKind.Null, readBack[0].GetProperty("notes").ValueKind);
        foreach (var notes in new[] { asked[2].Data, asked[^1].Data.GetProperty("notes"), readBack[1].GetProperty("notes") })
        {
            Assert.Equal(note, Assert.Single(notes.GetProperty("read").EnumerateArray()).GetGuid());
            Assert.Equal(JsonValueKind.Null, notes.GetProperty("saved").ValueKind);
        }

        foreach (var other in new[] { Beni, Citra })
        {
            using var client = UserFromHeader.ClientOf(api, other);
            Assert.DoesNotContain(await ChatAsync(client, "ide liburan buat cuti dong", source: "chat"), sse => sse.Name == "notes");
            Assert.DoesNotContain("Juli", _model.Requests[^1].Messages[0].Content, StringComparison.Ordinal);
        }
    }

    /// <summary>From a message in the chat to a note, and what the page needs for both.</summary>
    [Fact]
    public async Task What_was_told_is_proposed_and_saved_or_ignored_by_its_user_only()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Rounds(Writes("Begini."), Writes("their work"), Writes("Begitu."), Writes("a decision made"), Writes("Baik."));
        await using var api = CreateApi(model);
        using var ani = UserFromHeader.ClientOf(api, Ani);

        var first = await ProposeAsync(ani, await ChatAsync(ani, "aku sering lembur di gudang, cara bagi waktunya gimana?", source: "chat"));
        var second = await ProposeAsync(ani, await ChatAsync(ani, "akhirnya aku ambil cuti tiap Juli. ide liburannya?", source: "chat"));
        var question = await ChatAsync(ani, "apa itu kaizen?", source: "chat");

        Assert.Equal(("aku sering lembur di gudang", "context"), (Text(first, "text"), Text(first, "kind")));
        Assert.Equal(("akhirnya aku ambil cuti tiap Juli", "decision"), (Text(second, "text"), Text(second, "kind")));
        using var nothing = await AskForProposalAsync(ani, question);
        Assert.Equal(HttpStatusCode.NoContent, nothing.StatusCode);
        Assert.Equal(5, model.Requests.Count);
        Assert.Equal([IdIn(first), IdIn(second)], (await ProposalsAsync(ani)).GetProperty("open").EnumerateArray().Select(IdIn));
        Assert.Empty(await ListAsync(ani));

        foreach (var other in new[] { Beni, Citra })
        {
            using var client = UserFromHeader.ClientOf(api, other);
            using var ignoredByOther = await client.DeleteAsync($"{Path}/proposals/{IdIn(first)}", Ct);
            using var savedByOther = await client.PostAsJsonAsync(Path, new { text = "aku sering lembur", proposalId = IdIn(first) }, Ct);
            using var askedByOther = await AskForProposalAsync(client, question);
            using var deletedByOther = await client.DeleteAsync(Path, Ct);
            Assert.Equal(
                [HttpStatusCode.NotFound, HttpStatusCode.BadRequest, HttpStatusCode.NoContent],
                [ignoredByOther.StatusCode, savedByOther.StatusCode, askedByOther.StatusCode]);
            Assert.Empty((await ProposalsAsync(client)).GetProperty("open").EnumerateArray());
        }

        var note = (await SaveAsync(ani, new { text = "aku sering lembur di gudang B", proposalId = IdIn(first) })).GetProperty("note");
        using var ignored = await ani.DeleteAsync($"{Path}/proposals/{IdIn(second)}", Ct);

        Assert.Equal((first.GetProperty("conversationId").GetGuid(), HttpStatusCode.NoContent), (note.GetProperty("conversationId").GetGuid(), ignored.StatusCode));
        var after = await ProposalsAsync(ani);
        Assert.Equal((0, 1, 1), (after.GetProperty("open").GetArrayLength(), after.GetProperty("saved").GetInt32(), after.GetProperty("ignored").GetInt32()));

        // What was ignored goes with its conversation as well, and so does the note.
        using var deletedFirst = await ani.DeleteAsync($"/api/conversations/{first.GetProperty("conversationId").GetGuid()}", Ct);
        using var deletedSecond = await ani.DeleteAsync($"/api/conversations/{second.GetProperty("conversationId").GetGuid()}", Ct);
        after = await ProposalsAsync(ani);
        Assert.Equal((0, 0), (after.GetProperty("saved").GetInt32(), after.GetProperty("ignored").GetInt32()));
        Assert.Empty(await ListAsync(ani));
    }

    private static IReadOnlyList<ChatStreamUpdate> Writes(string text) => [new ChatTextDelta(text), new ChatCompleted(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)))];

    private static Guid IdIn(JsonElement json) => json.GetProperty("id").GetGuid();

    private static async Task<JsonElement> ProposalsAsync(HttpClient client) => (await client.GetFromJsonAsync<JsonElement>(Path, Ct)).GetProperty("proposals");

    private static Task<HttpResponseMessage> AskForProposalAsync(HttpClient client, IReadOnlyList<SseEvent> chat) =>
        client.PostAsJsonAsync($"{Path}/proposals", new { conversationId = chat[0].Data.GetProperty("conversationId").GetGuid(), replyId = IdIn(chat[^1].Data) }, Ct);

    private static async Task<JsonElement> ProposeAsync(HttpClient client, IReadOnlyList<SseEvent> chat)
    {
        using var response = await AskForProposalAsync(client, chat);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private ApiTestHost CreateApi(ScriptedChatModel? model = null) =>
        new(_database!, model ?? _model, configureServices: services => services.AddSingleton<IStartupFilter, UserFromHeader>().AddSingleton<ITextEmbedder>(new KeywordEmbedder()));

    private static string? Text(JsonElement json, string property) => json.GetProperty(property).GetString();

    private static Guid IdOf(JsonElement saved) => saved.GetProperty("note").GetProperty("id").GetGuid();

    private static async Task<JsonElement> SaveAsync(HttpClient client, object note)
    {
        using var response = await client.PostAsJsonAsync(Path, note, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<JsonElement>(Path, Ct)).GetProperty("notes").EnumerateArray()];

    private static async Task<Guid> AskAsync(HttpClient client) =>
        (await ChatAsync(client, "Halo", source: "chat"))[0].Data.GetProperty("conversationId").GetGuid();

    private static async Task<IReadOnlyList<SseEvent>> ChatAsync(HttpClient client, string message, string source)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message, source }, Ct);
        return Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
    }
}
