using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.AI.Ollama;

/// <summary>
/// <see cref="ITextEmbedder"/> backed by Ollama's POST /api/embed. Adds the model's document or
/// question prefix, sends a whole batch in one request, and checks the answer before trusting it.
/// </summary>
internal sealed partial class OllamaTextEmbedder(
    HttpClient httpClient, EmbeddingOptions options, ILogger<OllamaTextEmbedder> logger) : ITextEmbedder
{
    private const string EmbedPath = "api/embed";
    private const long NanosecondsPerMillisecond = 1_000_000;

    private static readonly OllamaEmbedOptions CpuOnly = new(GpuLayers: 0);

    public EmbeddingRecipe Recipe => options.Recipe;

    public async Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedDocumentsAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(texts);

        return texts.Count == 0
            ? []
            : await EmbedAsync(options.Model, [.. texts.Select(text => options.DocumentPrefix + text)], cancellationToken);
    }

    public async Task<ReadOnlyMemory<float>> EmbedQueryAsync(string text, EmbeddingRecipe recipe, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(recipe);

        var vectors = await EmbedAsync(recipe.Model, [recipe.QueryPrefix + text], cancellationToken);
        return vectors[0];
    }

    private async Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedAsync(string model, string[] inputs, CancellationToken cancellationToken)
    {
        var request = new OllamaEmbedRequest(model, inputs, options.CpuOnly ? CpuOnly : null);
        using var response = await SendAsync(request, cancellationToken);
        var answer = await ReadAnswerAsync(response, cancellationToken);
        var vectors = Validate(answer.Embeddings, inputs.Length);

        LogEmbedded(
            logger, model, inputs.Length, vectors[0].Length,
            (answer.TotalDurationNanoseconds ?? 0) / NanosecondsPerMillisecond);
        return [.. vectors.Select(vector => (ReadOnlyMemory<float>)vector)];
    }

    private async Task<HttpResponseMessage> SendAsync(OllamaEmbedRequest request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.PostAsJsonAsync(EmbedPath, request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new EmbeddingModelException(
                EmbeddingModelError.Unavailable,
                $"Ollama is not reachable at {httpClient.BaseAddress}. Is the container running?",
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Cancelled, but not by the caller: HttpClient.Timeout expired.
            throw new EmbeddingModelException(
                EmbeddingModelError.Unavailable, $"Ollama did not answer within {httpClient.Timeout}.", exception);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var detail = await ReadErrorAsync(response, cancellationToken);
            throw response.StatusCode == HttpStatusCode.NotFound
                ? new EmbeddingModelException(
                    EmbeddingModelError.ModelNotFound,
                    $"Embedding model '{request.Model}' is not installed in Ollama. Install it with: ollama pull {request.Model} ({detail})")
                : new EmbeddingModelException(
                    EmbeddingModelError.Failed, $"Ollama returned HTTP {(int)response.StatusCode} for embeddings: {detail}");
        }
    }

    private static async Task<OllamaEmbedResponse> ReadAnswerAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<OllamaEmbedResponse>(cancellationToken)
                ?? throw new EmbeddingModelException(EmbeddingModelError.Failed, "Ollama sent an empty embedding answer.");
        }
        catch (JsonException exception)
        {
            throw new EmbeddingModelException(
                EmbeddingModelError.Failed, "Ollama sent an embedding answer that is not valid JSON.", exception);
        }
    }

    /// <summary>One non-empty vector per input, all the same length: anything else would corrupt the index.</summary>
    private static IReadOnlyList<float[]> Validate(IReadOnlyList<float[]>? vectors, int expectedCount)
    {
        if (vectors is null || vectors.Count != expectedCount)
        {
            throw new EmbeddingModelException(
                EmbeddingModelError.Failed,
                $"Ollama returned {vectors?.Count ?? 0} embeddings for {expectedCount} texts.");
        }

        var dimensions = vectors[0]?.Length ?? 0;
        if (dimensions == 0 || vectors.Any(vector => vector is null || vector.Length != dimensions))
        {
            throw new EmbeddingModelException(
                EmbeddingModelError.Failed, "Ollama returned embeddings that are empty or of different lengths.");
        }

        return vectors;
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            return JsonSerializer.Deserialize<OllamaErrorResponse>(body)?.Error ?? body;
        }
        catch (JsonException)
        {
            return body;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Debug,
        Message = "Ollama embedded {Count} texts with {Model}: {Dimensions} dimensions in {DurationMs} ms")]
    private static partial void LogEmbedded(ILogger logger, string model, int count, int dimensions, long durationMs);
}
