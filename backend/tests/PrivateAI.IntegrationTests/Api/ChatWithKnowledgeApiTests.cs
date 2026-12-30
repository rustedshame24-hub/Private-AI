using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.TestSupport;
using static PrivateAI.TestSupport.KnowledgeApiCalls;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// POST /api/chat with <c>useKnowledge</c>: the real API, PostgreSQL, Qdrant and background worker; the chat
/// model is scripted and <see cref="KeywordEmbedder"/> stands in for the embedding model.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ChatWithKnowledgeApiTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>, IAsyncLifetime
{
    private static readonly GenerationStats Stats =
        new(promptTokens: 300, completionTokens: 8, duration: TimeSpan.FromSeconds(1));

    /// <summary>This test's own database, so documents other tests left processing never reach its search results.</summary>
    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Database =>
        _database ?? throw new InvalidOperationException("PostgreSQL is not available; call SkipUnlessServicesRun first.");

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Answer_from_the_documents_streams_its_sources_and_keeps_them_with_the_reply()
    {
        SkipUnlessServicesRun();
        var model = ScriptedChatModel.Replying(Stats, "12 hari, atau 73.951 jam ", "[1][2].");
        await using var api = CreateApi(model);
        using var client = api.CreateClient();
        var documentId = await UploadReadyAsync(client, "kebijakan-cuti.txt", "Karyawan tetap mendapat 12 hari cuti tahunan.");

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Berapa hari cuti tahunan?", useKnowledge = true }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "source", "sources", "delta", "delta", "done"], events.Select(sse => sse.Name));
        Assert.Equal("documents", events[1].Data.GetProperty("source").GetString());
        var streamed = Assert.Single(events[2].Data.GetProperty("sources").EnumerateArray());
        Assert.Equal(1, streamed.GetProperty("number").GetInt32());
        Assert.Equal(documentId, streamed.GetProperty("documentId").GetGuid());
        Assert.Equal("kebijakan-cuti.txt", streamed.GetProperty("fileName").GetString());
        Assert.Contains("12 hari cuti tahunan", streamed.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, streamed.GetProperty("pageNumber").ValueKind);
        Assert.Equal(1, streamed.GetProperty("version").GetInt32());
        Assert.InRange(streamed.GetProperty("uploadedAt").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow);
        Assert.Contains("12 hari cuti tahunan", model.LastRequest!.Messages[0].Content, StringComparison.Ordinal);

        var done = events[5].Data;
        Assert.Equal(1, done.GetProperty("sources").GetArrayLength());
        Assert.Equal("documents", done.GetProperty("answerSource").GetString());
        const string NotInThePassages = """{"numbers":["73.951"],"citations":[2]}""";
        Assert.Equal(NotInThePassages, done.GetProperty("check").GetRawText());

        var conversationId = events[0].Data.GetProperty("conversationId").GetGuid();
        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        var messages = conversation.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(JsonValueKind.Null, messages[0].GetProperty("sources").ValueKind);
        var saved = Assert.Single(messages[1].GetProperty("sources").EnumerateArray());
        Assert.Equal(documentId, saved.GetProperty("documentId").GetGuid());
        Assert.Equal(NotInThePassages, messages[1].GetProperty("check").GetRawText());
        Assert.Equal(JsonValueKind.Null, messages[0].GetProperty("check").ValueKind);
    }

    [Fact]
    public async Task When_no_document_matches_the_api_says_so_itself_and_the_sources_are_an_empty_list()
    {
        SkipUnlessServicesRun();
        var model = ScriptedChatModel.Replying(Stats, "Tidak terpakai.");
        await using var api = CreateApi(model);
        using var client = api.CreateClient();
        await UploadReadyAsync(client, "lembur.md", "# Lembur\n\nLembur maksimal 4 jam per hari.");

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Apa menu kantin hari ini?", useKnowledge = true }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "source", "sources", "delta", "done"], events.Select(sse => sse.Name));
        Assert.Equal(0, events[2].Data.GetProperty("sources").GetArrayLength());
        Assert.Equal(0, events[4].Data.GetProperty("sources").GetArrayLength());
        Assert.StartsWith("Informasi ini tidak ditemukan di dokumen.", events[4].Data.GetProperty("content").GetString(), StringComparison.Ordinal);
        Assert.Null(model.LastRequest);
    }

    [Fact]
    public async Task Embedding_model_outage_arrives_as_an_error_event_after_the_answer_source()
    {
        // The documents are searched once the answer source is known and sent, so the 200 status is already out.
        SkipUnlessServicesRun();
        var ollamaDown = new EmbeddingModelException(EmbeddingModelError.Unavailable, "Ollama is not reachable.");
        var model = ScriptedChatModel.Replying(Stats, "Tidak terpakai.");
        await using var api = CreateApi(model, KeywordEmbedder.Failing(ollamaDown));
        using var client = api.CreateClient();
        await WaitForIndexAsync(client, "ready");

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Berapa hari cuti?", source = "documents" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "source", "error"], events.Select(sse => sse.Name));
        Assert.Equal("EmbeddingUnavailable", events[2].Data.GetProperty("code").GetString());
        Assert.Null(model.LastRequest);
    }

    private void SkipUnlessServicesRun()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
    }

    private ApiTestHost CreateApi(ScriptedChatModel model, ITextEmbedder? embedder = null) =>
        new(Database, model, qdrant.Settings($"chat_{Guid.NewGuid():N}", KeywordEmbedder.Dimensions), embedder);

    /// <summary>Uploads text no other test uploads and waits until it can be searched.</summary>
    private static async Task<Guid> UploadReadyAsync(HttpClient client, string fileName, string text)
    {
        var id = await UploadReadyOrNotAsync(client, fileName, Encoding.UTF8.GetBytes($"{text}\n\nKode uji {Guid.NewGuid()}."));
        await WaitForStatusAsync(client, id, "ready");
        return id;
    }
}
