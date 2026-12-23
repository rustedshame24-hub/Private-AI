using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.AI;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.IntegrationTests.Ollama;

/// <summary>
/// Talks to the real Ollama container from Phase 1 through the same registration the API uses.
/// Skipped when Ollama is not running.
/// </summary>
public sealed class OllamaChatModelIntegrationTests
{
    // The small model answers in a few seconds, even when it first has to be loaded into the GPU.
    private const string FastModel = "llama3.2:3b-instruct-q4_K_M";
    private const string OllamaUrl = "http://127.0.0.1:11434/";

    // A model that thinks before answering unless told not to (ollama show: capabilities "thinking").
    private const string Qwen3 = "qwen3:8b";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Real_ollama_streams_a_reply_in_pieces_and_reports_its_speed()
    {
        await SkipUnlessOllamaIsRunningAsync();
        using var services = BuildServices();
        var model = services.GetRequiredService<IChatModel>();
        var request = new ChatRequest(FastModel,
            [new ChatTurn(ChatRole.User, "Dalam satu kalimat pendek: apa fungsi GPU untuk AI?")]);

        var reply = new StringBuilder();
        var pieces = 0;
        GenerationStats? stats = null;
        await foreach (var update in model.StreamReplyAsync(request, Ct))
        {
            switch (update)
            {
                case ChatTextDelta delta:
                    reply.Append(delta.Text);
                    pieces++;
                    break;
                case ChatCompleted completed:
                    stats = completed.Stats;
                    break;
            }
        }

        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"Reply in {pieces} pieces: {reply}");
        output?.WriteLine($"{stats?.CompletionTokens} tokens at {stats?.TokensPerSecond:F1} tokens/s");

        Assert.True(pieces > 1, "The reply should arrive in several streamed pieces.");
        Assert.NotNull(stats);
        Assert.True(stats.CompletionTokens > 0);
        Assert.True(stats.TokensPerSecond > 0);
    }

    [Fact]
    public async Task Real_ollama_reports_a_model_that_is_not_installed()
    {
        await SkipUnlessOllamaIsRunningAsync();
        using var services = BuildServices();
        var model = services.GetRequiredService<IChatModel>();
        var request = new ChatRequest("model-that-does-not-exist:1b", [new ChatTurn(ChatRole.User, "Halo")]);

        var error = await Assert.ThrowsAsync<ChatModelException>(async () =>
        {
            await foreach (var update in model.StreamReplyAsync(request, Ct))
            {
                Assert.Fail($"No reply expected, got {update}.");
            }
        });

        TestContext.Current.TestOutputHelper?.WriteLine(error.Message);
        Assert.Equal(ChatModelError.ModelNotFound, error.Error);
    }

    [Fact]
    public async Task Real_ollama_accepts_thinking_turned_off_for_a_model_that_cannot_think()
    {
        // Only Qwen3 is listed in ModelsWithThinkingOff, but a model that cannot think must not fail on think=false.
        await SkipUnlessOllamaIsRunningAsync();
        using var services = BuildServices();
        var request = new ChatRequest(FastModel, [new ChatTurn(ChatRole.User, "Jawab satu kata: ibu kota Indonesia?")], think: false);

        var (reply, _) = await AskAsync(services.GetRequiredService<IChatModel>(), request);

        Assert.False(string.IsNullOrWhiteSpace(reply));
    }

    [Fact]
    public async Task Real_ollama_replies_with_one_of_the_choices_even_when_asked_to_explain()
    {
        // The instruction tempts the model into prose; the JSON schema leaves it only the listed values.
        await SkipUnlessOllamaIsRunningAsync();
        using var services = BuildServices();
        string[] sources = ["absensi", "karyawan", "dokumen", "biasa"];
        var request = new ChatRequest(FastModel,
            [new ChatTurn(ChatRole.User, "Jelaskan panjang lebar, dari mana jawaban untuk 'siapa yang cuti kemarin?' sebaiknya diambil?")],
            temperature: 0, choice: new ChatReplyChoice("sumber", sources));

        var (reply, _) = await AskAsync(services.GetRequiredService<IChatModel>(), request);

        TestContext.Current.TestOutputHelper?.WriteLine(reply);
        using var json = JsonDocument.Parse(reply);
        var property = Assert.Single(json.RootElement.EnumerateObject());
        Assert.Equal("sumber", property.Name);
        Assert.Contains(property.Value.GetString(), sources);
    }

    /// <summary>
    /// Explicit: loads qwen3:8b (6 GB), which pushes the laptop's llama3.1:8b out of the GPU. Run with
    /// <c>-explicit only</c> after <c>ollama pull qwen3:8b</c>.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task Real_qwen3_answers_straight_away_with_thinking_off()
    {
        await SkipUnlessOllamaIsRunningAsync();
        using var services = BuildServices();
        var model = services.GetRequiredService<IChatModel>();
        ChatTurn[] question = [new ChatTurn(ChatRole.User, "Jawab satu kata: ibu kota Indonesia?")];

        var (off, offStats) = await AskAsync(model, new ChatRequest(Qwen3, question, contextWindowTokens: 4096, think: false));
        var (on, onStats) = await AskAsync(model, new ChatRequest(Qwen3, question, contextWindowTokens: 4096, think: true));

        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"think=false: {offStats.CompletionTokens} tokens, {offStats.TokensPerSecond:F1} tokens/s: {off}");
        output?.WriteLine($"think=true:  {onStats.CompletionTokens} tokens, {onStats.TokensPerSecond:F1} tokens/s: {on}");
        Assert.Contains("Jakarta", off, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Jakarta", on, StringComparison.OrdinalIgnoreCase);
        // The thinking is never part of the reply, and with it off the model writes only the answer.
        Assert.DoesNotContain("<think>", off, StringComparison.Ordinal);
        Assert.DoesNotContain("<think>", on, StringComparison.Ordinal);
        Assert.True(offStats.CompletionTokens < onStats.CompletionTokens, "Thinking off should write fewer tokens than thinking on.");
    }

    private static async Task<(string Reply, GenerationStats Stats)> AskAsync(IChatModel model, ChatRequest request)
    {
        var reply = new StringBuilder();
        GenerationStats? stats = null;
        await foreach (var update in model.StreamReplyAsync(request, Ct))
        {
            if (update is ChatTextDelta delta)
            {
                reply.Append(delta.Text);
            }
            else if (update is ChatCompleted completed)
            {
                stats = completed.Stats;
            }
        }

        return (reply.ToString(), stats ?? throw new InvalidOperationException("The reply ended without stats."));
    }

    private static ServiceProvider BuildServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ollama:BaseUrl"] = OllamaUrl })
            .Build();

        return new ServiceCollection()
            .AddLogging()
            .AddOllamaChatModel(configuration)
            .BuildServiceProvider(validateScopes: true);
    }

    private static async Task SkipUnlessOllamaIsRunningAsync()
    {
        using var client = new HttpClient { BaseAddress = new Uri(OllamaUrl), Timeout = TimeSpan.FromSeconds(2) };
        try
        {
            using var response = await client.GetAsync("api/version", Ct);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            Assert.Skip("Ollama is not running. Start it with: docker compose start ollama");
        }
    }
}
