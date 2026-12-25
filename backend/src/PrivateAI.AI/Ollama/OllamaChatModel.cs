using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.AI.Ollama;

/// <summary>
/// <see cref="IChatModel"/> backed by Ollama's POST /api/chat with streaming on: the same call as
/// the curl experiments in step 05, read line by line as Ollama writes it.
/// </summary>
internal sealed partial class OllamaChatModel(HttpClient httpClient, ILogger<OllamaChatModel> logger) : IChatModel
{
    private const string ChatPath = "api/chat";
    private const long NanosecondsPerTick = 100;
    private const string FunctionType = "function";
    private const string ObjectType = "object";
    private const string TextType = "string";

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

            foreach (var toolCall in chunk.Message?.ToolCalls ?? [])
            {
                yield return new ChatToolCallRequested(FromOllama(toolCall));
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
            [.. request.Messages.Select(ToOllama)],
            Stream: true,
            // Ollama cuts the oldest tokens without warning when a prompt exceeds its window (the system
            // prompt first). Sending the window the history was trimmed for keeps both sides in step.
            request is { ContextWindowTokens: null, Temperature: null } ? null : new OllamaChatOptions(request.ContextWindowTokens, request.Temperature),
            request.Tools is { } tools ? [.. tools.Select(ToOllama)] : null,
            request.Think,
            request.Choice is { } choice ? ToOllama(choice) : null);

    private static OllamaFormat ToOllama(ChatReplyChoice choice) =>
        new(
            ObjectType,
            new Dictionary<string, OllamaFormatProperty> { [choice.Field] = new(TextType, choice.Values) },
            [choice.Field]);

    private static OllamaMessage ToOllama(ChatTurn turn) => new(ToOllamaRole(turn.Role), turn.Content);

    // Every parameter is declared as text: the toolbox reads dates, numbers and names itself, so a
    // model that sends 0098383 as a number cannot lose the leading zeros on the way.
    private static OllamaTool ToOllama(ChatTool tool) =>
        new(FunctionType, new OllamaFunction(
            tool.Name,
            tool.Description,
            new OllamaParameters(
                ObjectType,
                tool.Parameters.ToDictionary(parameter => parameter.Name, parameter => new OllamaParameter(TextType, parameter.Description)),
                [.. tool.Parameters.Where(parameter => parameter.Required).Select(parameter => parameter.Name)])));

    private static string ToOllamaRole(ChatRole role) => role switch
    {
        ChatRole.System => "system",
        ChatRole.User => "user",
        ChatRole.Assistant => "assistant",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown chat role."),
    };

    /// <summary>
    /// Turns the model's arguments into text. Small models sometimes send a number or a boolean
    /// where text was asked for; their JSON text is kept as written. A null means "not given".
    /// </summary>
    private static ChatToolCall FromOllama(OllamaToolCall toolCall) =>
        new(
            toolCall.Function.Name,
            (toolCall.Function.Arguments ?? new Dictionary<string, JsonElement>())
                .Where(argument => argument.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                .ToDictionary(
                    argument => argument.Key,
                    argument => argument.Value.ValueKind == JsonValueKind.String
                        ? argument.Value.GetString()!
                        : argument.Value.GetRawText()));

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
