using System.Text.Json;
using System.Text.Json.Serialization;
using PrivateAI.Chat.Application;

namespace PrivateAI.AI.Ollama;

// JSON shapes of Ollama's /api/chat endpoint (https://github.com/ollama/ollama/blob/main/docs/api.md).
// Only the fields this application uses are declared; System.Text.Json ignores the rest.

/// <summary>
/// Body of POST /api/chat. Options are left out when null, so Ollama uses its own settings;
/// tools are left out when null, so the model can only answer in text; format is left out when null,
/// so the text is free.
/// </summary>
internal sealed record OllamaChatRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] IReadOnlyList<OllamaMessage> Messages,
    [property: JsonPropertyName("stream")] bool Stream,
    [property: JsonPropertyName("options"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    OllamaChatOptions? Options = null,
    [property: JsonPropertyName("tools"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<OllamaTool>? Tools = null,
    [property: JsonPropertyName("think"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? Think = null,
    [property: JsonPropertyName("format"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    OllamaFormat? Format = null);

/// <summary>
/// Structured output: a JSON schema Ollama holds the model to while it writes. Only the shape this application
/// asks for is declared: an object with text properties, each limited to a list of values.
/// </summary>
internal sealed record OllamaFormat(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("properties")] IReadOnlyDictionary<string, OllamaFormatProperty> Properties,
    [property: JsonPropertyName("required")] IReadOnlyList<string> Required);

internal sealed record OllamaFormatProperty(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("enum")] IReadOnlyList<string> Values);

/// <summary>
/// Model settings for one request: num_ctx is the context window in tokens, temperature how freely the model picks
/// its words, and num_predict after how many tokens it is cut off. Each is left out when null, so Ollama uses the model's own.
/// </summary>
internal sealed record OllamaChatOptions(
    [property: JsonPropertyName("num_ctx"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ContextWindowTokens,
    [property: JsonPropertyName("temperature"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Temperature,
    [property: JsonPropertyName("num_predict"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MaxReplyTokens)
{
    /// <summary><c>null</c> when the request leaves everything to Ollama.</summary>
    public static OllamaChatOptions? For(ChatRequest request) =>
        request is { ContextWindowTokens: null, Temperature: null, MaxReplyTokens: null }
            ? null
            : new OllamaChatOptions(request.ContextWindowTokens, request.Temperature, request.MaxReplyTokens);
}

/// <summary>
/// One chat message, sent and received. A received assistant message may carry the tool calls the model
/// asked for instead of text. Its "thinking" (with think on) is not read, so it never reaches the user.
/// </summary>
internal sealed record OllamaMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("tool_calls"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<OllamaToolCall>? ToolCalls = null);

/// <summary>A tool call. Ollama sends the arguments as a JSON object whose values may be of any type.</summary>
internal sealed record OllamaToolCall(
    [property: JsonPropertyName("function")] OllamaFunctionCall Function);

internal sealed record OllamaFunctionCall(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] IReadOnlyDictionary<string, JsonElement>? Arguments);

/// <summary>A tool the model may call, described as a function with a JSON schema for its parameters.</summary>
internal sealed record OllamaTool(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("function")] OllamaFunction Function);

internal sealed record OllamaFunction(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("parameters")] OllamaParameters Parameters);

internal sealed record OllamaParameters(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("properties")] IReadOnlyDictionary<string, OllamaParameter> Properties,
    [property: JsonPropertyName("required")] IReadOnlyList<string> Required);

internal sealed record OllamaParameter(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("description")] string Description);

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
