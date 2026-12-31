using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Identity;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.TestSupport;
using static PrivateAI.TestSupport.KnowledgeApiCalls;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// Who sees what (docs: "Rancangan R1c", section 4), through the real API, PostgreSQL and Qdrant. Ani and Beni work for
/// the same organisation, Citra for another. The requests say who they are in a header; a login will take its place (R7).
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class OwnershipApiTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>, IAsyncLifetime
{
    private const string Policy = "Karyawan tetap mendapat 12 hari cuti tahunan.";

    private static readonly FixedUser Ani = FixedUser.New();
    private static readonly FixedUser Beni = Ani.Colleague();
    private static readonly FixedUser Citra = FixedUser.New();

    private readonly ScriptedChatModel _model =
        ScriptedChatModel.Replying(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), "Baik.");

    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_conversation_does_not_exist_for_anyone_but_its_owner()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var ani = ClientOf(api, Ani);
        var id = await AskAsync(ani, "Rahasia Ani");
        var asked = _model.Requests.Count;

        foreach (var other in new[] { Beni, Citra })
        {
            using var client = ClientOf(api, other);
            Assert.Empty(await ListAsync(client, "/api/conversations"));
            using var read = await client.GetAsync($"/api/conversations/{id}", Ct);
            using var continued = await client.PostAsJsonAsync("/api/chat", new { conversationId = id, message = "Lanjut", source = "chat" }, Ct);
            using var deleted = await client.DeleteAsync($"/api/conversations/{id}", Ct);

            Assert.Equal(
                [HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound],
                [read.StatusCode, continued.StatusCode, deleted.StatusCode]);
        }

        Assert.Equal(asked, _model.Requests.Count);
        var conversation = await ani.GetFromJsonAsync<JsonElement>($"/api/conversations/{id}", Ct);
        Assert.Equal(2, conversation.GetProperty("messages").GetArrayLength());
        Assert.Equal(id, Assert.Single(await ListAsync(ani, "/api/conversations")).GetProperty("id").GetGuid());
    }

    /// <summary>A rating says what someone asked and what they were told, also to a colleague.</summary>
    [Fact]
    public async Task A_reply_is_rated_only_by_the_owner_of_its_conversation()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var ani = ClientOf(api, Ani);
        var id = await AskAsync(ani, "Rahasia Ani");
        var reply = (await ani.GetFromJsonAsync<JsonElement>($"/api/conversations/{id}", Ct)).GetProperty("messages")[1].GetProperty("id").GetGuid();
        var rating = $"/api/conversations/{id}/messages/{reply}/rating";
        using var rated = await ani.PutAsJsonAsync(rating, new { verdict = "right" }, Ct);
        Assert.Equal(HttpStatusCode.OK, rated.StatusCode);

        foreach (var other in new[] { Beni, Citra })
        {
            using var client = ClientOf(api, other);
            using var changed = await client.PutAsJsonAsync(rating, new { verdict = "wrong" }, Ct);
            using var takenBack = await client.DeleteAsync(rating, Ct);
            Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound], [changed.StatusCode, takenBack.StatusCode]);
        }

        var conversation = await ani.GetFromJsonAsync<JsonElement>($"/api/conversations/{id}", Ct);
        Assert.Equal("right", conversation.GetProperty("messages")[1].GetProperty("rating").GetProperty("verdict").GetString());
    }

    [Fact]
    public async Task Documents_are_shared_within_an_organisation_and_do_not_exist_outside_it()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var ani = ClientOf(api, Ani);
        using var beni = ClientOf(api, Beni);
        using var citra = ClientOf(api, Citra);
        var id = await UploadReadyOrNotAsync(ani, "cuti.txt", Encoding.UTF8.GetBytes(Policy));
        await WaitForStatusAsync(ani, id, "ready");

        Assert.Equal(id, Assert.Single(await ListAsync(beni, DocumentsPath)).GetProperty("id").GetGuid());
        Assert.Equal(id, Assert.Single(await SearchAsync(beni, "Berapa hari cuti?")).GetProperty("documentId").GetGuid());
        Assert.Empty(await ListAsync(citra, DocumentsPath));
        Assert.Empty(await SearchAsync(citra, "Berapa hari cuti?"));

        // Refused as unknown, and the document can still be found: its entries in the index were left alone.
        using var deletedByCitra = await citra.DeleteAsync($"{DocumentsPath}/{id}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, deletedByCitra.StatusCode);
        Assert.Single(await SearchAsync(ani, "Berapa hari cuti?"));

        using var deletedByBeni = await beni.DeleteAsync($"{DocumentsPath}/{id}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deletedByBeni.StatusCode);
        Assert.Empty(await ListAsync(ani, DocumentsPath));
    }

    /// <summary>The documents of another organisation must not even make the chat offer documents as a source.</summary>
    [Fact]
    public async Task A_chat_is_never_answered_from_the_documents_of_another_organisation()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var ani = ClientOf(api, Ani);
        using var citra = ClientOf(api, Citra);
        await WaitForStatusAsync(ani, await UploadReadyOrNotAsync(ani, "cuti.txt", Encoding.UTF8.GetBytes(Policy)), "ready");

        await AskAsync(citra, "Berapa hari cuti?", source: "documents");
        await AskAsync(citra, "Berapa hari cuti?", source: null);
        var toCitra = _model.Requests;
        await AskAsync(ani, "Berapa hari cuti?", source: "documents");

        Assert.All(toCitra, request => Assert.DoesNotContain(request.Messages, message => message.Content.Contains("12 hari", StringComparison.Ordinal)));
        Assert.Contains(_model.LastRequest!.Messages, message => message.Content.Contains("12 hari", StringComparison.Ordinal));
    }

    /// <summary>Refusing the file as a duplicate would tell Citra that someone else has it.</summary>
    [Fact]
    public async Task The_same_file_is_a_duplicate_only_within_an_organisation()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var ani = ClientOf(api, Ani);
        using var beni = ClientOf(api, Beni);
        using var citra = ClientOf(api, Citra);
        var file = Encoding.UTF8.GetBytes(Policy);
        await UploadReadyOrNotAsync(ani, "cuti.txt", file);

        using var fromBeni = await UploadAsync(beni, "salinan.txt", file);
        var fromCitra = await UploadReadyOrNotAsync(citra, "cuti.txt", file);

        Assert.Equal(HttpStatusCode.Conflict, fromBeni.StatusCode);
        await WaitForStatusAsync(citra, fromCitra, "ready");
        Assert.Equal(fromCitra, Assert.Single(await SearchAsync(citra, "Berapa hari cuti?")).GetProperty("documentId").GetGuid());
    }

    [Fact]
    public async Task An_unfinished_document_of_any_organisation_is_resumed_when_the_api_starts()
    {
        SkipUnlessServicesRun();
        var document = KnowledgeDocument.Upload(
            Citra.UserId, Citra.TenantId, "tertunda.txt", DocumentKind.PlainText, 64, new string('c', 64),
            [new DocumentSection(null, Policy)], DateTimeOffset.UtcNow);
        await using (var services = PostgresFixture.BuildServices(_database!, Citra))
        {
            await using var scope = services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentRepository>().Add(document);
            await scope.ServiceProvider.GetRequiredService<IKnowledgeUnitOfWork>().SaveChangesAsync(Ct);
        }

        await using var api = CreateApi();
        using var citra = ClientOf(api, Citra);

        await WaitForStatusAsync(citra, document.Id, "ready");
    }

    private static async Task<Guid> AskAsync(HttpClient client, string message, string? source = "chat")
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { message, source }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("done", events[^1].Name);
        return events[0].Data.GetProperty("conversationId").GetGuid();
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string path) =>
        [.. (await client.GetFromJsonAsync<JsonElement>(path, Ct)).EnumerateArray()];

    private static async Task<List<JsonElement>> SearchAsync(HttpClient client, string query)
    {
        using var response = await client.PostAsJsonAsync("/api/knowledge/search", new { query }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("results").EnumerateArray()];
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
            qdrant.Settings($"owners_{Guid.NewGuid():N}", KeywordEmbedder.Dimensions),
            configureServices: services => services.AddSingleton<IStartupFilter, UserFromHeader>());

    private static HttpClient ClientOf(ApiTestHost api, FixedUser user)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(UserFromHeader.UserHeader, user.UserId.Value.ToString());
        client.DefaultRequestHeaders.Add(UserFromHeader.TenantHeader, user.TenantId.Value.ToString());
        return client;
    }

    /// <summary>What a login will do: say on whose behalf the request runs, before anything else.</summary>
    private sealed class UserFromHeader : IStartupFilter
    {
        public const string UserHeader = "X-Test-User";
        public const string TenantHeader = "X-Test-Tenant";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext context, RequestDelegate rest) =>
            {
                context.RequestServices.GetRequiredService<RequestUser>().ActAs(
                    new UserId(Guid.Parse(context.Request.Headers[UserHeader].ToString())),
                    new TenantId(Guid.Parse(context.Request.Headers[TenantHeader].ToString())));
                return rest(context);
            });
            next(app);
        };
    }
}
