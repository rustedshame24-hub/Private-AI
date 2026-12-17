using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.AI.Ollama;

/// <summary>
/// <see cref="IChatModel"/> backed by Ollama's POST /api/chat with streaming on: the same call as
/// the curl experiments in step 05, read line by line as Ollama writes it.
/// </summary>
internal sealed partial class OllamaChatModel(HttpClient httpClient, ILogger<OllamaChatModel> logger) : IChatModel
{
    private const string ChatPath = "api/chat";
    private const long NanosecondsPerTick = 100;

    public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(
        ChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var response = await SendAsync(request, cancellationToken);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken));

        while (await ReadLineAsync(reader, cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var chunk = Parse(line);
            if (chunk.Error is not null)
            {
                throw new ChatModelException(ChatModelError.Failed, $"Ollama stopped while replying: {chunk.Error}");
            }

            if (!string.IsNullOrEmpty(chunk.Message?.Content))
            {
                yield return new ChatTextDelta(chunk.Message.Content);
            }

            if (chunk.Done)
            {
                var stats = ToStats(chunk);
                LogReplyCompleted(logger, request.Model, stats.CompletionTokens, stats.TokensPerSecond);
                yield return new ChatCompleted(stats);
                yield break;
            }
        }

        throw new ChatModelException(ChatModelError.Failed, "Ollama ended the reply stream before it was complete.");
    }

    private async Task<HttpResponseMessage> SendAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, ChatPath)
        {
            Content = JsonContent.Create(ToOllama(request)),
        };

        HttpResponseMessage response;
        try
        {
            // ResponseHeadersRead: hand the body over as it arrives instead of waiting for the whole reply.
            response = await httpClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new ChatModelException(
                ChatModelError.Unavailable,
                $"Ollama is not reachable at {httpClient.BaseAddress}. Is the container running?",
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Cancelled, but not by the caller: HttpClient.Timeout expired.
            throw new ChatModelException(
                ChatModelError.Unavailable, $"Ollama did not answer within {httpClient.Timeout}.", exception);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var detail = await ReadErrorAsync(response, cancellationToken);
            throw response.StatusCode == HttpStatusCode.NotFound
                ? new ChatModelException(
                    ChatModelError.ModelNotFound,
                    $"Model '{request.Model}' is not installed in Ollama. Install it with: ollama pull {request.Model} ({detail})")
                : new ChatModelException(
                    ChatModelError.Failed, $"Ollama returned HTTP {(int)response.StatusCode}: {detail}");
        }
    }

    private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadLineAsync(cancellationToken);
        }
        catch (IOException exception)
        {
            throw new ChatModelException(
                ChatModelError.Unavailable, "The connection to Ollama was lost while it was replying.", exception);
        }
    }

    private static OllamaChatChunk Parse(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<OllamaChatChunk>(line)
                ?? throw new ChatModelException(ChatModelError.Failed, "Ollama sent an empty reply line.");
        }
        catch (JsonException exception)
        {
            throw new ChatModelException(ChatModelError.Failed, "Ollama sent a reply line that is not valid JSON.", exception);
        }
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

    private static OllamaChatRequest ToOllama(ChatRequest request) =>
        new(
            request.Model,
            [.. request.Messages.Select(turn => new OllamaMessage(ToOllamaRole(turn.Role), turn.Content))],
            Stream: true,
            // Ollama cuts the oldest tokens without warning when a prompt exceeds its window (the system
            // prompt first). Sending the window the history was trimmed for keeps both sides in step.
            request.ContextWindowTokens is { } tokens ? new OllamaChatOptions(tokens) : null);

    private static string ToOllamaRole(ChatRole role) => role switch
    {
        ChatRole.System => "system",
        ChatRole.User => "user",
        ChatRole.Assistant => "assistant",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown chat role."),
    };

    private static GenerationStats ToStats(OllamaChatChunk chunk) =>
        new(
            promptTokens: chunk.PromptEvalCount ?? 0,
            completionTokens: chunk.EvalCount ?? 0,
            duration: TimeSpan.FromTicks((chunk.EvalDurationNanoseconds ?? 0) / NanosecondsPerTick));

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Ollama reply finished: {Model}, {CompletionTokens} tokens at {TokensPerSecond:F1} tokens/s")]
    private static partial void LogReplyCompleted(ILogger logger, string model, int completionTokens, double tokensPerSecond);
}
