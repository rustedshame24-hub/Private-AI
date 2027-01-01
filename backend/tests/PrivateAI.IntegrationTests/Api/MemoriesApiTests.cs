using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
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

    private ApiTestHost CreateApi() =>
        new(_database!, _model, configureServices: services => services.AddSingleton<IStartupFilter, UserFromHeader>().AddSingleton<ITextEmbedder>(new KeywordEmbedder()));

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

    private static async Task<Guid> AskAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo", source = "chat" }, Ct);
        return Sse.Parse(await response.Content.ReadAsStringAsync(Ct))[0].Data.GetProperty("conversationId").GetGuid();
    }
}
