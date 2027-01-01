using System.ComponentModel.DataAnnotations;

namespace PrivateAI.Chat.Application;

/// <summary>
/// Settings from the "Chat" section of appsettings.json, with the system prompt and possibly the models of the
/// customer's folder; validated when the API starts.
/// </summary>
public sealed class ChatOptions : IValidatableObject
{
    public const string SectionName = "Chat";

    /// <summary>Model used when the user does not pick one. Must be in <see cref="AllowedModels"/>.</summary>
    [Required]
    public string DefaultModel { get; set; } = string.Empty;

    /// <summary>Models the user may pick. Every one must be installed in Ollama (ollama pull).</summary>
    /// <remarks>
    /// Set per environment (appsettings.Development.json, appsettings.Production.json), never in appsettings.json:
    /// .NET merges lists from two files by position, so the server would also offer the laptop's later models.
    /// </remarks>
    [MinLength(1)]
    public IList<string> AllowedModels { get; set; } = [];

    /// <summary>
    /// Models that think before answering (Qwen3) but should answer straight away: Ollama gets think=false. Each
    /// round of a reply would otherwise first write hundreds of thinking tokens. A list, not settings per model:
    /// model names hold ':', which configuration reads as a section separator.
    /// </summary>
    public IList<string> ModelsWithThinkingOff { get; set; } = [];

    /// <summary>
    /// How freely the model picks its words, from 0 (always the likeliest) to 2; sent to Ollama with every round of a
    /// reply. Lower answers the same question the same way more often, but is no guarantee of a right answer.
    /// <c>null</c> keeps each model's own: its Modelfile's (qwen3: 0.6), or Ollama's 0.8 when it sets none (llama3.1).
    /// </summary>
    /// <remarks>Set per environment from the explicit quality tests (docs/arsitektur/01-cara-kerja.md ("Bagian A"), section 10), not guessed.</remarks>
    [Range(0.0, 2.0)]
    public double? Temperature { get; set; }

    /// <summary>
    /// Instructions sent to the model before every conversation; never stored as chat history. Set from the customer's
    /// folder (prompts/system.md), not in appsettings.
    /// </summary>
    [Required]
    public string SystemPrompt { get; set; } = string.Empty;

    /// <summary>
    /// How many tokens the model can see at once; sent to Ollama as num_ctx with every chat request, so
    /// document passages are never cut off silently. Keep equal to OLLAMA_CONTEXT_LENGTH in infrastructure/.env,
    /// or Ollama reloads the model whenever another client asks with its own size.
    /// </summary>
    [Range(1024, 131072)]
    public int ContextWindowTokens { get; set; } = 4096;

    /// <summary>Part of the context window kept free for the reply; the rest is for system prompt and history.</summary>
    [Range(256, 32768)]
    public int ReplyTokenReserve { get; set; } = 1024;

    /// <summary>
    /// How long nobody has written in a conversation before it is summarised in the background. One that is about to outgrow
    /// <see cref="HistoryTokenBudget"/> does not wait for it.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "1.00:00:00")]
    public TimeSpan SummariseAfter { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Longest message a user may send, in characters.</summary>
    [Range(1, 100_000)]
    public int MaxMessageLength { get; set; } = 8000;

    /// <summary>Tokens available for system prompt plus history.</summary>
    public int HistoryTokenBudget => ContextWindowTokens - ReplyTokenReserve;

    /// <summary>False for a model in <see cref="ModelsWithThinkingOff"/>; otherwise null, so the model server decides.</summary>
    public bool? ThinkFor(string model) => ModelsWithThinkingOff.Contains(model, StringComparer.Ordinal) ? false : null;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!AllowedModels.Contains(DefaultModel, StringComparer.Ordinal))
        {
            yield return new ValidationResult(
                $"DefaultModel '{DefaultModel}' must be one of AllowedModels.", [nameof(DefaultModel)]);
        }

        foreach (var model in ModelsWithThinkingOff.Where(model => !AllowedModels.Contains(model, StringComparer.Ordinal)))
        {
            yield return new ValidationResult(
                $"ModelsWithThinkingOff names '{model}', which is not one of AllowedModels.", [nameof(ModelsWithThinkingOff)]);
        }

        if (ReplyTokenReserve >= ContextWindowTokens)
        {
            yield return new ValidationResult(
                "ReplyTokenReserve must be smaller than ContextWindowTokens, or no history fits.", [nameof(ReplyTokenReserve)]);
        }
    }
}
