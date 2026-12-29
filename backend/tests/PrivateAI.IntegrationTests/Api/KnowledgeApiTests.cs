using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.TestSupport;
using static PrivateAI.TestSupport.KnowledgeApiCalls;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// The knowledge endpoints end to end: the real API, PostgreSQL and Qdrant (throwaway containers) and the
/// real background worker. Only the embedding model is replaced, by <see cref="KeywordEmbedder"/>.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class KnowledgeApiTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>, IAsyncLifetime
{
    private const string SearchPath = "/api/knowledge/search";
    private const string ChatUi = "http://localhost:3000";

    private static readonly GenerationStats Stats =
        new(promptTokens: 1, completionTokens: 1, duration: TimeSpan.FromSeconds(1));

    /// <summary>This test's own database, so documents other tests left processing never reach its list or search.</summary>
    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Database =>
        _database ?? throw new InvalidOperationException("PostgreSQL is not available; call SkipUnlessServicesRun first.");

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // --- Upload and background processing ---

    [Fact]
    public async Task Uploaded_text_file_is_accepted_and_becomes_ready_in_the_background()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await UploadAsync(client, "kebijakan-cuti.txt", UniqueText("Karyawan tetap mendapat 12 hari cuti tahunan."));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var accepted = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("kebijakan-cuti.txt", accepted.GetProperty("fileName").GetString());
        Assert.Equal("text", accepted.GetProperty("kind").GetString());
        Assert.Equal("processing", accepted.GetProperty("status").GetString());

        var ready = await WaitForStatusAsync(client, accepted.GetProperty("id").GetGuid(), "ready");
        Assert.True(ready.GetProperty("chunkCount").GetInt32() >= 1);
        Assert.Equal(JsonValueKind.String, ready.GetProperty("processedAt").ValueKind);
    }

    [Fact]
    public async Task Document_that_cannot_be_indexed_ends_as_failed_with_the_reason()
    {
        SkipUnlessServicesRun();
        var ollamaDown = new EmbeddingModelException(EmbeddingModelError.Unavailable, "Ollama is not reachable. Is the container running?");
        await using var api = CreateApi(embedder: KeywordEmbedder.Failing(ollamaDown));
        using var client = api.CreateClient();

        var id = await UploadReadyOrNotAsync(client, "gagal.md", UniqueText("# Lembur\n\nLembur maksimal 4 jam."));

        var failed = await WaitForStatusAsync(client, id, "failed");
        Assert.Equal("Ollama is not reachable. Is the container running?", failed.GetProperty("failureReason").GetString());
    }

    [Fact]
    public async Task Document_left_processing_is_resumed_when_the_api_starts()
    {
        SkipUnlessServicesRun();
        // As if the API stopped in the middle of processing: the document is stored but still processing.
        var document = KnowledgeDocument.Upload(
            "tertunda.txt", DocumentKind.PlainText, 64, HashOf(Guid.NewGuid().ToString()),
            [new DocumentSection(null, "Prosedur kebakaran: keluar lewat jalur evakuasi.")], DateTimeOffset.UtcNow);
        await AddDocumentAsync(document);

        await using var api = CreateApi();
        using var client = api.CreateClient();

        await WaitForStatusAsync(client, document.Id, "ready");
    }

    // --- Upload validation ---

    [Fact]
    public async Task Unsupported_file_type_returns_400()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await UploadAsync(client, "program.exe", UniqueText("MZ"));

        await AssertValidationErrorAsync(response, "file", "not supported");
    }

    [Fact]
    public async Task Upload_without_a_file_field_returns_400()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        using var form = new MultipartFormDataContent { { new StringContent("halo"), "catatan" } };

        using var response = await client.PostAsync(DocumentsPath, form, Ct);

        await AssertValidationErrorAsync(response, "file", "one file");
    }

    [Fact]
    public async Task Upload_with_two_files_returns_400()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(UniqueText("satu")), "file", "satu.txt" },
            { new ByteArrayContent(UniqueText("dua")), "file", "dua.txt" },
        };

        using var response = await client.PostAsync(DocumentsPath, form, Ct);

        await AssertValidationErrorAsync(response, "file", "one file");
    }

    [Fact]
    public async Task Upload_that_is_not_a_form_returns_415()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(DocumentsPath, new { file = "kebijakan.txt" }, Ct);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Broken_multipart_body_returns_400()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        using var content = new StringContent("--batas\r\nbukan form yang selesai");
        content.Headers.ContentType = new("multipart/form-data") { Parameters = { new("boundary", "batas") } };

        using var response = await client.PostAsync(DocumentsPath, content, Ct);

        await AssertValidationErrorAsync(response, "file", "multipart");
    }

    [Fact]
    public async Task Damaged_pdf_returns_422_with_the_reason()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await UploadAsync(client, "rusak.pdf", UniqueText("bukan pdf"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("UnreadableDocument", problem.GetProperty("code").GetString());
        Assert.Contains("PDF", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Same_file_twice_returns_409_with_the_existing_document()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var content = UniqueText("Lembur harus disetujui supervisor.");
        var first = await UploadReadyOrNotAsync(client, "lembur.txt", content);

        using var second = await UploadAsync(client, "lembur-salinan.txt", content);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await second.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("DuplicateDocument", problem.GetProperty("code").GetString());
        Assert.Equal(first, problem.GetProperty("documentId").GetGuid());
        Assert.Equal("lembur.txt", problem.GetProperty("fileName").GetString());
    }

    // --- Versions ---

    [Fact]
    public async Task A_newer_version_replaces_the_older_one_in_search_and_both_stay_in_the_list()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var first = await UploadReadyOrNotAsync(client, "kebakaran.txt", UniqueText("Saat kebakaran, tunggu di ruangan."));
        await WaitForStatusAsync(client, first, "ready");

        var second = await UploadReadyOrNotAsync(client, "kebakaran-2027.txt", UniqueText("Saat kebakaran, gunakan tangga darurat."), replaces: first);
        var newer = await WaitForStatusAsync(client, second, "ready");
        var older = await WaitForStatusAsync(client, first, "replaced");

        Assert.Equal((2, first), (newer.GetProperty("version").GetInt32(), newer.GetProperty("replacesId").GetGuid()));
        Assert.Equal((1, JsonValueKind.Null), (older.GetProperty("version").GetInt32(), older.GetProperty("replacesId").ValueKind));
        Assert.Equal([second], (await SearchAsync(client, "kebakaran")).EnumerateArray().Select(hit => hit.GetProperty("documentId").GetGuid()).Distinct());

        // Deleting the newer one must not quietly bring back the rules it replaced.
        using var deleted = await client.DeleteAsync($"{DocumentsPath}/{second}", Ct);
        Assert.Equal(0, (await SearchAsync(client, "kebakaran")).GetArrayLength());
        await WaitForStatusAsync(client, first, "replaced");
    }

    [Fact]
    public async Task Same_file_name_returns_409_with_the_existing_document_until_the_user_says_what_it_is()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var first = await UploadReadyOrNotAsync(client, "lembur.txt", UniqueText("Lembur harus disetujui supervisor."));
        await WaitForStatusAsync(client, first, "ready");
        var content = UniqueText("Lembur harus disetujui manajer.");

        using var asked = await UploadAsync(client, "Lembur.txt", content);
        using var kept = await UploadAsync(client, "Lembur.txt", content, keepBoth: "true");

        Assert.Equal(HttpStatusCode.Conflict, asked.StatusCode);
        var problem = await asked.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("SameFileName", problem.GetProperty("code").GetString());
        Assert.Equal(first, problem.GetProperty("documentId").GetGuid());
        Assert.Equal(("lembur.txt", "ready", 1), (
            problem.GetProperty("fileName").GetString(), problem.GetProperty("status").GetString(), problem.GetProperty("version").GetInt32()));
        Assert.True(problem.GetProperty("uploadedAt").GetDateTimeOffset() > DateTimeOffset.UnixEpoch);
        Assert.Equal(HttpStatusCode.Accepted, kept.StatusCode);
    }

    [Fact]
    public async Task A_document_that_cannot_get_a_newer_version_returns_409()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var missing = Guid.CreateVersion7();

        using var response = await UploadAsync(client, "lembur.txt", UniqueText("Lembur."), replaces: missing.ToString());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(("DocumentNotReplaceable", missing), (problem.GetProperty("code").GetString(), problem.GetProperty("documentId").GetGuid()));
    }

    [Fact]
    public async Task Version_fields_that_cannot_be_read_return_400()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var replaces = await UploadAsync(client, "lembur.txt", UniqueText("Lembur."), replaces: "yang-lama");
        using var keepBoth = await UploadAsync(client, "lembur.txt", UniqueText("Lembur."), keepBoth: "mungkin");

        await AssertValidationErrorAsync(replaces, "replaces", "id of the document");
        await AssertValidationErrorAsync(keepBoth, "keepBoth", "true or false");
    }

    /// <summary>The API stopped while the newer version was being processed, and earlier before old chunks were removed.</summary>
    [Fact]
    public async Task Versions_are_finished_after_a_restart()
    {
        SkipUnlessServicesRun();
        var older = StoredDocument("Prosedur kebakaran: tunggu di ruangan.");
        older.MarkReady(1, DateTimeOffset.UtcNow);
        var newer = StoredDocument("Prosedur kebakaran: keluar lewat jalur evakuasi.", new PreviousVersion(older.Id, older.Version));
        var replaced = StoredDocument("Aturan sandi yang lama.");
        replaced.MarkReady(3, DateTimeOffset.UtcNow);
        replaced.MarkReplaced();
        foreach (var document in new[] { older, newer, replaced })
        {
            await AddDocumentAsync(document);
        }

        await using var api = CreateApi();
        using var client = api.CreateClient();

        await WaitForStatusAsync(client, newer.Id, "ready");
        await WaitForStatusAsync(client, older.Id, "replaced");
        foreach (var id in new[] { older.Id, replaced.Id })
        {
            for (var attempt = 0; attempt < 100 && await ChunkCountAsync(client, id) > 0; attempt++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
            }

            Assert.Equal(0, await ChunkCountAsync(client, id));
        }

        Assert.Equal([newer.Id], (await SearchAsync(client, "kebakaran")).EnumerateArray().Select(hit => hit.GetProperty("documentId").GetGuid()).Distinct());
    }

    private static KnowledgeDocument StoredDocument(string text, PreviousVersion? previous = null) =>
        KnowledgeDocument.Upload(
            $"{Guid.NewGuid():N}.txt",
            DocumentKind.PlainText,
            64,
            HashOf(Guid.NewGuid().ToString()),
            [new DocumentSection(null, text)],
            DateTimeOffset.UtcNow,
            previous);

    private static async Task<int> ChunkCountAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonElement>($"{DocumentsPath}?limit=200", Ct))
            .EnumerateArray().Single(document => document.GetProperty("id").GetGuid() == id).GetProperty("chunkCount").GetInt32();

    // --- Cross-site request protection ---

    [Fact]
    public async Task Upload_from_another_website_is_refused_before_anything_is_stored()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var fileName = $"titipan-{Guid.NewGuid():N}.txt";

        using var response = await UploadAsync(client, fileName, UniqueText("Dokumen titipan penyerang."), origin: "http://evil.example");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("OriginNotAllowed", problem.GetProperty("code").GetString());
        var list = await client.GetFromJsonAsync<JsonElement>($"{DocumentsPath}?limit=200", Ct);
        Assert.DoesNotContain(list.EnumerateArray(), document => document.GetProperty("fileName").GetString() == fileName);
    }

    [Theory]
    [InlineData(ChatUi)]
    [InlineData("http://localhost")] // the API's own pages, e.g. Swagger UI
    public async Task Upload_from_the_chat_ui_or_the_api_itself_is_accepted(string origin)
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await UploadAsync(client, "sandi.txt", UniqueText("Kata sandi diganti setiap 90 hari."), origin);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    // --- List ---

    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public async Task List_limit_outside_1_to_200_returns_400(int limit)
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await client.GetAsync($"{DocumentsPath}?limit={limit}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // --- Search ---

    [Fact]
    public async Task Search_finds_the_passage_of_a_ready_document_with_its_source()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var id = await UploadReadyOrNotAsync(client, "sop-mold.md", UniqueText("# Ganti mold\n\nMatikan heater sebelum mengganti mold."));
        await WaitForStatusAsync(client, id, "ready");

        var results = await SearchAsync(client, "Bagaimana cara ganti mold?");

        var hit = Assert.Single(results.EnumerateArray());
        Assert.Equal(id, hit.GetProperty("documentId").GetGuid());
        Assert.Equal("sop-mold.md", hit.GetProperty("fileName").GetString());
        Assert.Contains("Matikan heater", hit.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.True(hit.GetProperty("score").GetDouble() > 0.9);
    }

    [Fact]
    public async Task Search_without_a_relevant_document_returns_no_results()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var id = await UploadReadyOrNotAsync(client, "cuti.txt", UniqueText("Cuti tahunan 12 hari."));
        await WaitForStatusAsync(client, id, "ready");

        var results = await SearchAsync(client, "Siapa juara Piala Dunia 2022?");

        Assert.Empty(results.EnumerateArray());
    }

    [Fact]
    public async Task Search_with_an_empty_query_returns_400()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(SearchPath, new { query = "  " }, Ct);

        await AssertValidationErrorAsync(response, "query", "empty");
    }

    [Theory]
    [InlineData(EmbeddingModelError.Unavailable, HttpStatusCode.ServiceUnavailable, "EmbeddingUnavailable")]
    [InlineData(EmbeddingModelError.ModelNotFound, HttpStatusCode.ServiceUnavailable, "EmbeddingModelNotFound")]
    [InlineData(EmbeddingModelError.Failed, HttpStatusCode.BadGateway, "EmbeddingFailed")]
    public async Task Search_when_the_embedding_model_fails_returns_an_error_the_ui_can_act_on(
        EmbeddingModelError error, HttpStatusCode expectedStatus, string expectedCode)
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi(embedder: KeywordEmbedder.Failing(new EmbeddingModelException(error, "Ollama said no.")));
        using var client = api.CreateClient();

        await WaitForIndexAsync(client, "ready");

        using var response = await client.PostAsJsonAsync(SearchPath, new { query = "cuti" }, Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        Assert.Equal("Ollama said no.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Malformed_json_is_a_400_even_when_the_api_throws_on_bad_requests()
    {
        SkipUnlessServicesRun();
        // Development turns binding failures into exceptions; they must still answer 400, not 500.
        await using var api = CreateApi(configureServices: services =>
            services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true));
        using var client = api.CreateClient();
        using var body = new StringContent("{ bukan json", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(SearchPath, body, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // --- Delete ---

    [Fact]
    public async Task Deleted_document_disappears_from_the_list_and_from_search()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi();
        using var client = api.CreateClient();
        var id = await UploadReadyOrNotAsync(client, "kebakaran.txt", UniqueText("Saat kebakaran, gunakan tangga darurat."));
        await WaitForStatusAsync(client, id, "ready");

        using var deleted = await client.DeleteAsync($"{DocumentsPath}/{id}", Ct);
        using var deletedAgain = await client.DeleteAsync($"{DocumentsPath}/{id}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
        var list = await client.GetFromJsonAsync<JsonElement>($"{DocumentsPath}?limit=200", Ct);
        Assert.DoesNotContain(list.EnumerateArray(), document => document.GetProperty("id").GetGuid() == id);
        Assert.DoesNotContain((await SearchAsync(client, "kebakaran")).EnumerateArray(), hit => hit.GetProperty("documentId").GetGuid() == id);
    }

    /// <summary>The API stops after the user deleted the document and before its chunks could be removed.</summary>
    [Fact]
    public async Task Deleting_is_finished_after_a_restart()
    {
        SkipUnlessServicesRun();
        var settings = qdrant.Settings($"api_{Guid.NewGuid():N}", KeywordEmbedder.Dimensions);
        Guid id;
        await using (var first = new ApiTestHost(Database, ScriptedChatModel.Replying(Stats, "x"), settings))
        {
            using var client = first.CreateClient();
            id = await UploadReadyOrNotAsync(client, "kebakaran.txt", UniqueText("Saat kebakaran, gunakan tangga darurat."));
            await WaitForStatusAsync(client, id, "ready");
        }

        await using (var withoutQdrant = new ApiTestHost(
            Database, ScriptedChatModel.Replying(Stats, "x"), new Dictionary<string, string?>(settings) { ["Qdrant:Url"] = ApiTestHost.NoQdrantUrl }))
        {
            using var client = withoutQdrant.CreateClient();
            using var deleted = await client.DeleteAsync($"{DocumentsPath}/{id}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Empty((await client.GetFromJsonAsync<JsonElement>(DocumentsPath, Ct)).EnumerateArray());
        }

        Assert.Equal(DocumentStatus.Deleting, await StatusAsync(id));

        await using var restarted = new ApiTestHost(Database, ScriptedChatModel.Replying(Stats, "x"), settings);
        using var reopened = restarted.CreateClient();
        await WaitForIndexAsync(reopened, "ready");
        for (var attempt = 0; attempt < 100 && await StatusAsync(id) is DocumentStatus.Deleting; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
        }

        Assert.Null(await StatusAsync(id));
        using var raw = new Qdrant.Client.QdrantClient(new Uri(qdrant.Url), qdrant.ApiKey);
        Assert.Equal(0UL, await raw.CountAsync($"{settings["Qdrant:CollectionName"]}_active", cancellationToken: Ct));
    }

    // --- The index ---

    [Fact]
    public async Task After_the_passage_settings_change_the_index_is_built_again_when_the_api_starts()
    {
        SkipUnlessServicesRun();
        var settings = qdrant.Settings($"api_{Guid.NewGuid():N}", KeywordEmbedder.Dimensions);
        settings["Knowledge:Chunking:EnoughCharacters"] = "2000";
        settings["Knowledge:Chunking:MaxChunkCharacters"] = "2000";
        Guid id;
        await using (var before = new ApiTestHost(Database, ScriptedChatModel.Replying(Stats, "x"), settings))
        {
            using var client = before.CreateClient();
            id = await UploadReadyOrNotAsync(client, "cuti.txt", Encoding.UTF8.GetBytes(
                string.Join("\n\n", Enumerable.Range(1, 12).Select(number => $"Aturan cuti nomor {number}: ajukan ke atasan langsung paling lambat tujuh hari sebelumnya."))));
            Assert.Equal(1, (await WaitForStatusAsync(client, id, "ready")).GetProperty("chunkCount").GetInt32());
        }

        settings["Knowledge:Chunking:EnoughCharacters"] = "100";
        settings["Knowledge:Chunking:MaxChunkCharacters"] = "200";
        await using var after = new ApiTestHost(Database, ScriptedChatModel.Replying(Stats, "x"), settings);
        using var reopened = after.CreateClient();
        var index = await WaitForIndexAsync(reopened, "ready");

        Assert.Equal((1, 1, true), (index.GetProperty("documentsDone").GetInt32(), index.GetProperty("documentsTotal").GetInt32(), index.GetProperty("searchable").GetBoolean()));
        var chunks = (await WaitForStatusAsync(reopened, id, "ready")).GetProperty("chunkCount").GetInt32();
        Assert.Equal(6, chunks); // two rules of 85 characters each
        Assert.NotEmpty((await SearchAsync(reopened, "cuti")).EnumerateArray());
    }

    [Fact]
    public async Task While_qdrant_is_down_the_index_says_why_it_waits_and_uploads_are_kept()
    {
        SkipUnlessServicesRun();
        await using var api = CreateApi(qdrantUrl: ApiTestHost.NoQdrantUrl);
        using var client = api.CreateClient();

        var index = await WaitForIndexAsync(client, "waiting");
        var id = await UploadReadyOrNotAsync(client, "menunggu.txt", UniqueText("Lembur maksimal 4 jam."));

        Assert.False(index.GetProperty("searchable").GetBoolean());
        Assert.Contains("Qdrant is not reachable", index.GetProperty("problem").GetString(), StringComparison.Ordinal);
        await WaitForStatusAsync(client, id, "processing");
    }

    // --- Helpers ---

    private void SkipUnlessServicesRun()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
    }

    /// <summary>Stores a document straight in this test's database, as if an earlier API run had saved it.</summary>
    private async Task AddDocumentAsync(KnowledgeDocument document)
    {
        await using var services = PostgresFixture.BuildServices(Database);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentRepository>().Add(document);
        await scope.ServiceProvider.GetRequiredService<IKnowledgeUnitOfWork>().SaveChangesAsync(Ct);
    }

    private async Task<DocumentStatus?> StatusAsync(Guid id)
    {
        await using var services = PostgresFixture.BuildServices(Database);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentRepository>().GetStatusAsync(id, Ct);
    }

    /// <summary>The API against the throwaway services, with a database and a Qdrant collection of this test's own.</summary>
    private ApiTestHost CreateApi(
        ITextEmbedder? embedder = null, string? qdrantUrl = null, Action<IServiceCollection>? configureServices = null) =>
        new(
            Database,
            ScriptedChatModel.Replying(Stats, "x"),
            qdrant.Settings($"api_{Guid.NewGuid():N}", KeywordEmbedder.Dimensions, url: qdrantUrl),
            embedder,
            configureServices);

    /// <summary>Text that no other test uploads, so the duplicate check never trips by accident.</summary>
    private static byte[] UniqueText(string text) => Encoding.UTF8.GetBytes($"{text}\n\nKode uji {Guid.NewGuid()}.");

    private static string HashOf(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static async Task<JsonElement> SearchAsync(HttpClient client, string query)
    {
        using var response = await client.PostAsJsonAsync(SearchPath, new { query }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("results");
    }

    private static async Task AssertValidationErrorAsync(HttpResponseMessage response, string field, string expected)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var error = Assert.Single(problem.GetProperty("errors").GetProperty(field).EnumerateArray()).GetString();
        Assert.Contains(expected, error, StringComparison.OrdinalIgnoreCase);
    }
}
