using System.Text.Json.Serialization;

namespace PrivateAI.AI.Ollama;

// JSON shapes of Ollama's /api/embed endpoint (https://github.com/ollama/ollama/blob/main/docs/api.md).
// Ollama returns the vectors already normalised to length 1.

/// <summary>Body of POST /api/embed: several texts in one request. Options are left out when null.</summary>
internal sealed record OllamaEmbedRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("input")] IReadOnlyList<string> Input,
    [property: JsonPropertyName("options"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    OllamaEmbedOptions? Options = null);

/// <summary>Model settings for one request. num_gpu is how many model layers go to the GPU; 0 keeps it on the CPU.</summary>
internal sealed record OllamaEmbedOptions(
    [property: JsonPropertyName("num_gpu")] int GpuLayers);

/// <summary>Answer of POST /api/embed: one vector per input, in the same order.</summary>
internal sealed record OllamaEmbedResponse(
    [property: JsonPropertyName("embeddings")] IReadOnlyList<float[]>? Embeddings,
    [property: JsonPropertyName("prompt_eval_count")] int? PromptEvalCount,
    [property: JsonPropertyName("total_duration")] long? TotalDurationNanoseconds);
