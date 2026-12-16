using System.Text;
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
