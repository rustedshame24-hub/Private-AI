using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using PrivateAI.IntegrationTests.Ollama;

namespace PrivateAI.IntegrationTests.Knowledge;

/// <summary>
/// Measures what a RAG question costs on a small GPU: the question is embedded with the embedding model,
/// then answered by the chat model. If both do not fit in GPU memory together, Ollama unloads one to load
/// the other, and every question pays for reloading. This prints, per step, how long it took, how much of
/// that was loading, and which models are in GPU memory afterwards.
/// Explicit because it loads the 8B chat model and changes what is in GPU memory. Run it with:
/// dotnet build tests/PrivateAI.IntegrationTests
/// tests/PrivateAI.IntegrationTests/bin/Debug/net10.0/PrivateAI.IntegrationTests.exe -class "PrivateAI.IntegrationTests.Knowledge.ModelSwapMeasurementTests" -explicit only -showLiveOutput
/// (dotnet test hides the output of tests that pass; the xUnit runner in the test executable shows it.)
/// </summary>
public sealed class ModelSwapMeasurementTests
{
    /// <summary>The API's default chat model (Chat:DefaultModel in appsettings.json).</summary>
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    /// <summary>The API's embedding model (Embedding:Model), which runs on the CPU (Embedding:CpuOnly).</summary>
    private const string EmbeddingModel = "bge-m3:567m";

    /// <summary>Chunks per embedding request while indexing; small, so the indexing loop stops soon after the chat.</summary>
    private const int IndexingBatchSize = 4;

    /// <summary>Answers measured while indexing; fewer than <see cref="Rounds"/> because each can take minutes.</summary>
    private const int IndexingRounds = 2;

    private const int Rounds = 3;
    private const double NanosecondsPerMillisecond = 1_000_000;
    private const double BytesPerGigabyte = 1024 * 1024 * 1024;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <param name="embeddingModel">The Ollama embedding model.</param>
    /// <param name="contextLength">num_ctx for the embedding model; 0 keeps the model's own (8192 for bge-m3).</param>
    /// <param name="cpuOnly">Sends num_gpu 0 so the embedding model stays out of GPU memory.</param>
    [Theory(Explicit = true)]
    [InlineData("nomic-embed-text:v1.5", 0, false)]
    [InlineData("bge-m3:567m", 0, false)]
    [InlineData("bge-m3:567m", 1024, false)]
    [InlineData("bge-m3:567m", 0, true)]
    public async Task Question_cycle_of_embedding_then_chat(string embeddingModel, int contextLength, bool cpuOnly)
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var client = new HttpClient { BaseAddress = new Uri(OllamaTestServer.Url), Timeout = TimeSpan.FromMinutes(5) };
        var options = new Dictionary<string, int>();
        if (contextLength > 0)
        {
            options["num_ctx"] = contextLength;
        }

        if (cpuOnly)
        {
            options["num_gpu"] = 0;
        }

        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture,
            $"=== {embeddingModel} (num_ctx {(contextLength > 0 ? contextLength : "default")}, {(cpuOnly ? "CPU only" : "GPU")}) + {ChatModel}");
        report.AppendLine(CultureInfo.InvariantCulture, $"Start: {await LoadedModelsAsync(client)}");

        await StepAsync(report, client, "chat (warm-up)", () => ChatAsync(client));
        for (var round = 1; round <= Rounds; round++)
        {
            await StepAsync(report, client, $"round {round}: embed question", () => EmbedAsync(client, embeddingModel, options));
            await StepAsync(report, client, $"round {round}: chat answer", () => ChatAsync(client));
        }

        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
    }

    /// <summary>
    /// Indexing cost: one batch of full-size chunks (the processor sends 32 at a time), once on the GPU and
    /// once on the CPU, and how close the two sets of vectors are (1.000 = identical).
    /// </summary>
    [Theory(Explicit = true)]
    [InlineData("nomic-embed-text:v1.5")]
    [InlineData("bge-m3:567m")]
    public async Task Batch_of_full_size_chunks_on_gpu_and_on_cpu(string embeddingModel)
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var client = new HttpClient { BaseAddress = new Uri(OllamaTestServer.Url), Timeout = TimeSpan.FromMinutes(10) };
        var chunks = FullSizeChunks();

        var (gpuVectors, gpuTime) = await EmbedBatchAsync(client, embeddingModel, chunks, new Dictionary<string, int>());
        var (cpuVectors, cpuTime) = await EmbedBatchAsync(client, embeddingModel, chunks, new Dictionary<string, int> { ["num_gpu"] = 0 });

        var closest = gpuVectors.Zip(cpuVectors, (gpu, cpu) => OllamaTextEmbedderIntegrationTests.Cosine(gpu, cpu)).Min();
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"=== {embeddingModel}: {chunks.Length} chunks of ~{chunks.Average(chunk => chunk.Length):F0} characters\n" +
            $"GPU {gpuTime.TotalMilliseconds:F0} ms ({gpuTime.TotalMilliseconds / chunks.Length:F0} ms per chunk), " +
            $"CPU {cpuTime.TotalMilliseconds:F0} ms ({cpuTime.TotalMilliseconds / chunks.Length:F0} ms per chunk), " +
            $"lowest GPU/CPU cosine {closest:F4}"));
    }

    /// <summary>
    /// Does indexing slow the chat down? The embedding model works on the CPU while the chat model answers on
    /// the GPU, but the CPU also feeds the GPU. Measures the same answer alone, then while full-size chunks are
    /// embedded on the CPU without pause, as when a large document is being indexed. Each line is written as
    /// soon as it is measured, so a slow run shows its progress.
    /// </summary>
    /// <param name="embeddingThreads">num_thread for the embedding model; 0 lets Ollama pick (all physical cores).</param>
    [Theory(Explicit = true)]
    [InlineData(0)]
    [InlineData(4)]
    public async Task Chat_speed_while_a_document_is_indexed_on_the_cpu(int embeddingThreads)
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var client = new HttpClient { BaseAddress = new Uri(OllamaTestServer.Url), Timeout = TimeSpan.FromMinutes(10) };
        var embedOptions = new Dictionary<string, int> { ["num_gpu"] = 0 };
        if (embeddingThreads > 0)
        {
            embedOptions["num_thread"] = embeddingThreads;
        }

        var chunks = FullSizeChunks();
        await UnloadAsync(client, EmbeddingModel); // num_thread only takes effect when the model loads
        await PostAsync(client, "api/embed", new { model = EmbeddingModel, input = chunks[0], options = embedOptions });
        await LongChatAsync(client);
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine(
            $"=== {ChatModel}, while {EmbeddingModel} indexes on the CPU with {(embeddingThreads > 0 ? $"{embeddingThreads} threads" : "Ollama's default threads")}: {await LoadedModelsAsync(client)}");
        for (var round = 1; round <= Rounds; round++)
        {
            output?.WriteLine($"alone, round {round}:          {Speed(await LongChatAsync(client))}");
        }

        var indexedChunks = 0;
        var indexingTime = Stopwatch.StartNew();
        using var stopIndexing = new CancellationTokenSource();
        var indexing = Task.Run(async () =>
        {
            for (var next = 0; !stopIndexing.IsCancellationRequested; next = (next + IndexingBatchSize) % chunks.Length)
            {
                await PostAsync(client, "api/embed", new { model = EmbeddingModel, input = chunks[next..(next + IndexingBatchSize)], options = embedOptions });
                indexedChunks += IndexingBatchSize;
            }
        }, Ct);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), Ct);
            for (var round = 1; round <= IndexingRounds; round++)
            {
                output?.WriteLine($"while indexing, round {round}: {Speed(await LongChatAsync(client))}");
            }
        }
        finally
        {
            await stopIndexing.CancelAsync();
            await indexing;
        }

        output?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"indexing meanwhile: {indexedChunks} chunks in {indexingTime.Elapsed.TotalSeconds:F0} s ({indexingTime.Elapsed.TotalMilliseconds / indexedChunks:F0} ms per chunk)"));
    }

    private static async Task UnloadAsync(HttpClient client, string model) =>
        await PostAsync(client, "api/generate", new { model, keep_alive = 0 });

    /// <summary>"12.3 s total, 180 tokens at 45.1 tokens/s, prompt 0.2 s".</summary>
    private static string Speed(JsonElement response)
    {
        var tokens = response.GetProperty("eval_count").GetInt32();
        var generating = response.GetProperty("eval_duration").GetInt64() / NanosecondsPerMillisecond / 1000;
        return string.Create(CultureInfo.InvariantCulture,
            $"{response.GetProperty("total_duration").GetInt64() / NanosecondsPerMillisecond / 1000,5:F1} s total, " +
            $"{tokens} tokens at {tokens / generating,5:F1} tokens/s, " +
            $"prompt {response.GetProperty("prompt_eval_duration").GetInt64() / NanosecondsPerMillisecond / 1000:F1} s");
    }

    /// <summary>A fixed-length answer (200 tokens), the size of a typical chat reply.</summary>
    private static Task<JsonElement> LongChatAsync(HttpClient client) => PostAsync(client, "api/generate", new
    {
        model = ChatModel,
        prompt = "Jelaskan langkah-langkah mengganti mold pada mesin injeksi plastik secara rinci.",
        stream = false,
        options = new { num_predict = 200, num_ctx = 4096 },
    });

    /// <summary>Times the second of two identical calls, so loading the model is not counted.</summary>
    private static async Task<(float[][] Vectors, TimeSpan Elapsed)> EmbedBatchAsync(
        HttpClient client, string model, string[] chunks, Dictionary<string, int> options)
    {
        await PostAsync(client, "api/embed", new { model, input = chunks[0], options });
        var timer = Stopwatch.StartNew();
        var response = await PostAsync(client, "api/embed", new { model, input = chunks, options });
        var elapsed = timer.Elapsed;
        var vectors = response.GetProperty("embeddings").EnumerateArray()
            .Select(vector => vector.EnumerateArray().Select(value => value.GetSingle()).ToArray())
            .ToArray();
        return (vectors, elapsed);
    }

    /// <summary>32 different chunks just under the chunker's 1500-character limit.</summary>
    private static string[] FullSizeChunks()
    {
        var sentences = Enumerable.Range(1, 600)
            .Select(i => string.Create(CultureInfo.InvariantCulture,
                $"Langkah {i}: periksa tekanan hidrolik mesin nomor {i % 17} dan catat hasilnya di lembar QC shift {i % 3 + 1}."))
            .ToArray();
        var chunks = new string[32];
        var next = 0;
        for (var c = 0; c < chunks.Length; c++)
        {
            var chunk = new StringBuilder();
            while (chunk.Length + sentences[next].Length + 1 < 1500)
            {
                chunk.Append(sentences[next++]).Append(' ');
            }

            chunks[c] = chunk.ToString().TrimEnd();
        }

        return chunks;
    }

    private static async Task StepAsync(StringBuilder report, HttpClient client, string label, Func<Task<JsonElement>> call)
    {
        var timer = Stopwatch.StartNew();
        var response = await call();
        var elapsed = timer.Elapsed;
        var loading = response.TryGetProperty("load_duration", out var load) ? load.GetInt64() / NanosecondsPerMillisecond : 0;
        report.AppendLine(CultureInfo.InvariantCulture,
            $"{label,-26} {elapsed.TotalMilliseconds,7:F0} ms (loading {loading,6:F0} ms) -> {await LoadedModelsAsync(client)}");
    }

    private static Task<JsonElement> ChatAsync(HttpClient client) => PostAsync(client, "api/generate", new
    {
        model = ChatModel,
        prompt = "Jawab dengan satu kata: apa warna langit?",
        stream = false,
        options = new { num_predict = 1 },
    });

    private static Task<JsonElement> EmbedAsync(HttpClient client, string model, Dictionary<string, int> options) =>
        PostAsync(client, "api/embed", new { model, input = "Berapa hari jatah libur tahunan karyawan tetap?", options });

    private static async Task<JsonElement> PostAsync(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync(path, body, Ct);
        if (!response.IsSuccessStatusCode)
        {
            Assert.Skip($"Ollama answered {(int)response.StatusCode} for {path}: {await response.Content.ReadAsStringAsync(Ct)}");
        }

        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    /// <summary>Models Ollama holds in memory, e.g. "bge-m3:567m 1.1/1.1 GB in GPU".</summary>
    private static async Task<string> LoadedModelsAsync(HttpClient client)
    {
        var running = await client.GetFromJsonAsync<JsonElement>("api/ps", Ct);
        var models = running.GetProperty("models").EnumerateArray()
            .Select(model => string.Create(CultureInfo.InvariantCulture,
                $"{model.GetProperty("name").GetString()} {model.GetProperty("size_vram").GetInt64() / BytesPerGigabyte:F1}/{model.GetProperty("size").GetInt64() / BytesPerGigabyte:F1} GB in GPU"))
            .ToList();
        return models.Count == 0 ? "(nothing loaded)" : string.Join("; ", models);
    }
}
