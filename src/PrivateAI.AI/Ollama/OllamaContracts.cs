using System.Text.Json.Serialization;

namespace PrivateAI.AI.Ollama;

// JSON shapes of Ollama's /api/chat endpoint (https://github.com/ollama/ollama/blob/main/docs/api.md).
// Only the fields this application uses are declared; System.Text.Json ignores the rest.

/// <summary>Body of POST /api/chat.</summary>
internal sealed record OllamaChatRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] IReadOnlyList<OllamaMessage> Messages,
    [property: JsonPropertyName("stream")] bool Stream);

internal sealed record OllamaMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);

/// <summary>
/// One line of the streamed response (newline-delimited JSON). Every line carries a piece of
/// text; the last line has <c>done: true</c> plus token counts and timings in nanoseconds.
/// A line with <c>error</c> means generation failed part way.
/// </summary>
internal sealed record OllamaChatChunk(
    [property: JsonPropertyName("message")] OllamaMessage? Message,
    [property: JsonPropertyName("done")] bool Done,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("prompt_eval_count")] int? PromptEvalCount,
    [property: JsonPropertyName("eval_count")] int? EvalCount,
    [property: JsonPropertyName("eval_duration")] long? EvalDurationNanoseconds);

/// <summary>Body Ollama returns with a non-success HTTP status.</summary>
internal sealed record OllamaErrorResponse(
    [property: JsonPropertyName("error")] string? Error);
