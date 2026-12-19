using System.ComponentModel.DataAnnotations;

namespace PrivateAI.AI.Ollama;

/// <summary>Settings from the "Ollama" section of appsettings.json; validated when the API starts.</summary>
public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";

    /// <summary>
    /// Ollama's address. 127.0.0.1 rather than "localhost" because Docker publishes the port on
    /// IPv4 only, and "localhost" may try IPv6 (::1) first.
    /// </summary>
    [Required]
    public Uri BaseUrl { get; set; } = new("http://127.0.0.1:11434/");

    /// <summary>
    /// Longest wait for Ollama to start answering. Generous because the first request after a
    /// pause loads the model from disk into the GPU, which can take tens of seconds.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:30:00")]
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromMinutes(5);
}
