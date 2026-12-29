using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.AI.Ollama;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.UnitTests.AI;

public sealed class OllamaTextEmbedderTests
{
    private const string Model = "nomic-embed-text:v1.5";

    private static readonly Uri OllamaUrl = new("http://127.0.0.1:11434/");

    private static readonly EmbeddingOptions NomicOptions = new()
    {
        Model = Model,
        DocumentPrefix = "search_document: ",
        QueryPrefix = "search_query: ",
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Happy path ---

    [Fact]
    public async Task Documents_are_sent_in_one_request_with_the_document_prefix()
    {
        var handler = Replying("""{"model":"nomic-embed-text:v1.5","embeddings":[[0.1,0.2],[0.3,0.4]]}""");

        await CreateEmbedder(handler).EmbedDocumentsAsync(["Ganti mold.", "Cek suhu."], Ct);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(new Uri(OllamaUrl, "api/embed"), request.Uri);
        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal(Model, body.RootElement.GetProperty("model").GetString());
        Assert.Equal(
            ["search_document: Ganti mold.", "search_document: Cek suhu."],
            body.RootElement.GetProperty("input").EnumerateArray().Select(input => input.GetString()));
    }

    [Fact]
    public async Task Document_vectors_come_back_in_input_order()
    {
        var handler = Replying("""{"embeddings":[[0.1,0.2],[0.3,0.4]]}""");

        var vectors = await CreateEmbedder(handler).EmbedDocumentsAsync(["a", "b"], Ct);

        Assert.Equal([0.1f, 0.2f], vectors[0].ToArray());
        Assert.Equal([0.3f, 0.4f], vectors[1].ToArray());
    }

    [Fact]
    public async Task Question_is_sent_with_the_query_prefix()
    {
        var handler = Replying("""{"embeddings":[[0.5,0.6]]}""");

        var vector = await CreateEmbedder(handler).EmbedQueryAsync("Bagaimana ganti mold?", NomicOptions.Recipe, Ct);

        Assert.Equal([0.5f, 0.6f], vector.ToArray());
        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.Equal("search_query: Bagaimana ganti mold?", body.RootElement.GetProperty("input")[0].GetString());
    }

    /// <summary>While an index for a new model is being built, the one in use still needs the previous model.</summary>
    [Fact]
    public async Task Question_is_embedded_with_the_model_and_prefix_of_the_index_it_is_compared_with()
    {
        var handler = Replying("""{"embeddings":[[0.5,0.6]]}""");

        await CreateEmbedder(handler).EmbedQueryAsync("ganti mold", new EmbeddingRecipe("previous-model", "", "tanya: "), Ct);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.Equal("previous-model", body.RootElement.GetProperty("model").GetString());
        Assert.Equal("tanya: ganti mold", body.RootElement.GetProperty("input")[0].GetString());
    }

    [Fact]
    public async Task Models_without_prefixes_get_the_text_unchanged()
    {
        var handler = Replying("""{"embeddings":[[0.5]]}""");
        var options = new EmbeddingOptions { Model = "bge-m3", DocumentPrefix = "", QueryPrefix = "" };

        await CreateEmbedder(handler, options).EmbedQueryAsync("ganti mold", options.Recipe, Ct);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.Equal("ganti mold", body.RootElement.GetProperty("input")[0].GetString());
    }

    [Fact]
    public async Task Cpu_only_asks_ollama_to_put_no_model_layers_on_the_gpu()
    {
        var handler = Replying("""{"embeddings":[[0.5]]}""");
        var options = new EmbeddingOptions { Model = "bge-m3:567m", DocumentPrefix = "", QueryPrefix = "", CpuOnly = true };

        await CreateEmbedder(handler, options).EmbedDocumentsAsync(["ganti mold"], Ct);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.Equal(0, body.RootElement.GetProperty("options").GetProperty("num_gpu").GetInt32());
    }

    [Fact]
    public async Task Without_cpu_only_ollama_decides_where_the_model_runs()
    {
        var handler = Replying("""{"embeddings":[[0.5]]}""");
        var options = new EmbeddingOptions { Model = "bge-m3:567m", DocumentPrefix = "", QueryPrefix = "", CpuOnly = false };

        await CreateEmbedder(handler, options).EmbedQueryAsync("ganti mold", options.Recipe, Ct);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.TryGetProperty("options", out _), "No options should be sent.");
    }

    [Fact]
    public async Task Empty_document_list_needs_no_request()
    {
        var handler = Replying("""{"embeddings":[]}""");

        var vectors = await CreateEmbedder(handler).EmbedDocumentsAsync([], Ct);

        Assert.Empty(vectors);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_question_is_a_programming_error(string question)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => CreateEmbedder(Replying("{}")).EmbedQueryAsync(question, NomicOptions.Recipe, Ct));
    }

    // --- Ollama problems ---

    [Fact]
    public async Task Missing_model_says_how_to_install_it()
    {
        var handler = FakeHttpMessageHandler.Returning(
            HttpStatusCode.NotFound, """{"error":"model \"nomic-embed-text:v1.5\" not found, try pulling it first"}""");

        var error = await Assert.ThrowsAsync<EmbeddingModelException>(
            () => CreateEmbedder(handler).EmbedQueryAsync("halo", NomicOptions.Recipe, Ct));

        Assert.Equal(EmbeddingModelError.ModelNotFound, error.Error);
        Assert.Contains($"ollama pull {Model}", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Server_error_is_reported_with_ollamas_explanation()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, """{"error":"out of memory"}""");

        var error = await Assert.ThrowsAsync<EmbeddingModelException>(
            () => CreateEmbedder(handler).EmbedDocumentsAsync(["a"], Ct));

        Assert.Equal(EmbeddingModelError.Failed, error.Error);
        Assert.Contains("out of memory", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Error_that_is_not_json_is_reported_as_it_came()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.BadGateway, "upstream proxy error", "text/plain");

        var error = await Assert.ThrowsAsync<EmbeddingModelException>(
            () => CreateEmbedder(handler).EmbedQueryAsync("halo", NomicOptions.Recipe, Ct));

        Assert.Contains("upstream proxy error", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unreachable_ollama_is_reported_as_unavailable()
    {
        var handler = FakeHttpMessageHandler.Throwing(new HttpRequestException("Connection refused"));

        var error = await Assert.ThrowsAsync<EmbeddingModelException>(
            () => CreateEmbedder(handler).EmbedDocumentsAsync(["a"], Ct));

        Assert.Equal(EmbeddingModelError.Unavailable, error.Error);
    }

    [Fact]
    public async Task Timeout_is_reported_as_unavailable()
    {
        var handler = FakeHttpMessageHandler.Throwing(new TaskCanceledException("HttpClient.Timeout elapsed"));

        var error = await Assert.ThrowsAsync<EmbeddingModelException>(
            () => CreateEmbedder(handler).EmbedQueryAsync("halo", NomicOptions.Recipe, Ct));

        Assert.Equal(EmbeddingModelError.Unavailable, error.Error);
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_turned_into_an_error()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var handler = new FakeHttpMessageHandler((_, token) => Task.FromCanceled<HttpResponseMessage>(token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateEmbedder(handler).EmbedQueryAsync("halo", NomicOptions.Recipe, cancelled.Token));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"embeddings":null}""")]
    [InlineData("""{"embeddings":[[0.1,0.2]]}""")]
    [InlineData("""{"embeddings":[[0.1,0.2],[]]}""")]
    [InlineData("""{"embeddings":[[0.1,0.2],[0.3]]}""")]
    public async Task Unusable_answer_fails_loudly(string body)
    {
        var handler = Replying(body);

        var error = await Assert.ThrowsAsync<EmbeddingModelException>(
            () => CreateEmbedder(handler).EmbedDocumentsAsync(["a", "b"], Ct));

        Assert.Equal(EmbeddingModelError.Failed, error.Error);
    }

    private static FakeHttpMessageHandler Replying(string body) => FakeHttpMessageHandler.Returning(HttpStatusCode.OK, body);

    private static OllamaTextEmbedder CreateEmbedder(FakeHttpMessageHandler handler, EmbeddingOptions? options = null) =>
        new(
            new HttpClient(handler) { BaseAddress = OllamaUrl, Timeout = TimeSpan.FromSeconds(30) },
            options ?? NomicOptions,
            NullLogger<OllamaTextEmbedder>.Instance);
}
