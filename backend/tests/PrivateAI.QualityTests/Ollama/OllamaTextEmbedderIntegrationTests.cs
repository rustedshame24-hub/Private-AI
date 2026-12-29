using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.AI;
using PrivateAI.AI.Ollama;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.RAG.Qdrant;

namespace PrivateAI.QualityTests.Ollama;

/// <summary>
/// The configured embedding model (bge-m3 on the CPU) in the Phase 1 Ollama container, through the same
/// registration the API uses. Skipped when Ollama is not running.
/// </summary>
public sealed class OllamaTextEmbedderIntegrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Configured_model_makes_one_normalised_vector_per_text_of_the_size_qdrant_expects()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var services = BuildServices();
        var embedder = services.GetRequiredService<ITextEmbedder>();

        var vectors = await embedder.EmbedDocumentsAsync(["Prosedur ganti mold.", "Kebijakan cuti tahunan."], Ct);

        Assert.Equal(2, vectors.Count);
        Assert.All(vectors, vector =>
        {
            Assert.Equal(new QdrantOptions().VectorSize, vector.Length);
            Assert.Equal(1.0, Length(vector.Span), precision: 3);
        });
    }

    /// <summary>
    /// Starts with the model unloaded: Ollama reuses a loaded model when a request does not mention num_gpu,
    /// so without unloading this test would pass even if the adapter forgot to send it.
    /// </summary>
    [Fact]
    public async Task Cpu_only_keeps_the_model_out_of_gpu_memory()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        var modelName = new EmbeddingOptions().Model;
        using var client = new HttpClient { BaseAddress = new Uri(OllamaTestServer.Url) };
        await UnloadAsync(client, modelName);
        using var services = BuildServices();

        var embedder = services.GetRequiredService<ITextEmbedder>();
        await embedder.EmbedQueryAsync("halo", embedder.Recipe, Ct);

        var model = Assert.Single(await LoadedAsync(client), loaded => loaded.GetProperty("name").GetString() == modelName);
        Assert.Equal(0, model.GetProperty("size_vram").GetInt64());
    }

    [Fact]
    public async Task Question_lands_closer_to_the_passage_that_answers_it()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var services = BuildServices();
        var embedder = services.GetRequiredService<ITextEmbedder>();

        var passages = await embedder.EmbedDocumentsAsync(
        [
            "Sebelum mengganti mold, matikan heater dan tunggu suhu turun di bawah 60 derajat.",
            "Karyawan tetap mendapat cuti tahunan 12 hari kerja setelah satu tahun bekerja.",
        ], Ct);
        var question = await embedder.EmbedQueryAsync("Apa yang harus dilakukan sebelum ganti mold?", embedder.Recipe, Ct);

        var toMold = Cosine(question.Span, passages[0].Span);
        var toLeave = Cosine(question.Span, passages[1].Span);
        TestContext.Current.TestOutputHelper?.WriteLine($"mold: {toMold:F3}, cuti: {toLeave:F3}");
        Assert.True(toMold > toLeave, $"Expected the mold passage to be closer ({toMold:F3} vs {toLeave:F3}).");
    }

    [Fact]
    public async Task Missing_embedding_model_is_reported_with_the_install_command()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var services = BuildServices(model: "model-yang-tidak-ada:1b");
        var embedder = services.GetRequiredService<ITextEmbedder>();

        var error = await Assert.ThrowsAsync<EmbeddingModelException>(() => embedder.EmbedQueryAsync("halo", embedder.Recipe, Ct));

        TestContext.Current.TestOutputHelper?.WriteLine(error.Message);
        Assert.Equal(EmbeddingModelError.ModelNotFound, error.Error);
        Assert.Contains("ollama pull model-yang-tidak-ada:1b", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Asks Ollama to unload the model (like "ollama stop") and waits until it is gone.</summary>
    private static async Task UnloadAsync(HttpClient client, string model)
    {
        using var response = await client.PostAsJsonAsync("api/generate", new { model, keep_alive = 0 }, Ct);
        response.EnsureSuccessStatusCode();
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (!(await LoadedAsync(client)).Any(loaded => loaded.GetProperty("name").GetString() == model))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), Ct);
        }

        Assert.Fail($"Ollama did not unload {model} within 10 seconds.");
    }

    private static async Task<List<JsonElement>> LoadedAsync(HttpClient client)
    {
        var running = await client.GetFromJsonAsync<JsonElement>("api/ps", Ct);
        return [.. running.GetProperty("models").EnumerateArray()];
    }

    internal static ServiceProvider BuildServices(string? model = null, string? documentPrefix = null, string? queryPrefix = null)
    {
        var settings = new Dictionary<string, string?> { ["Ollama:BaseUrl"] = OllamaTestServer.Url };
        if (model is not null)
        {
            settings["Embedding:Model"] = model;
        }

        if (documentPrefix is not null)
        {
            settings["Embedding:DocumentPrefix"] = documentPrefix;
        }

        if (queryPrefix is not null)
        {
            settings["Embedding:QueryPrefix"] = queryPrefix;
        }

        return new ServiceCollection()
            .AddLogging()
            .AddOllamaTextEmbedder(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider(validateScopes: true);
    }

    internal static double Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double dot = 0, lengthA = 0, lengthB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            lengthA += a[i] * a[i];
            lengthB += b[i] * b[i];
        }

        return dot / (Math.Sqrt(lengthA) * Math.Sqrt(lengthB));
    }

    private static double Length(ReadOnlySpan<float> vector)
    {
        double sum = 0;
        foreach (var value in vector)
        {
            sum += value * value;
        }

        return Math.Sqrt(sum);
    }
}

/// <summary>Where the Phase 1 Ollama container listens, and a quick check that it is up.</summary>
internal static class OllamaTestServer
{
    public const string Url = "http://127.0.0.1:11434/";

    public static async Task SkipUnlessRunningAsync(CancellationToken cancellationToken)
    {
        using var client = new HttpClient { BaseAddress = new Uri(Url), Timeout = TimeSpan.FromSeconds(2) };
        try
        {
            using var response = await client.GetAsync("api/version", cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            Assert.Skip("Ollama is not running. Start it with: docker compose start ollama");
        }
    }
}
