namespace PrivateAI.Domain.Conversations;

/// <summary>
/// Measurements the model reports for one generated reply. Kept with the reply so the
/// chat history doubles as a record of how fast each model answered.
/// </summary>
public sealed record GenerationStats
{
    public GenerationStats(int promptTokens, int completionTokens, TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(promptTokens);
        ArgumentOutOfRangeException.ThrowIfNegative(completionTokens);
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);

        PromptTokens = promptTokens;
        CompletionTokens = completionTokens;
        Duration = duration;
    }

    /// <summary>Tokens the model read: system prompt, conversation history and the new question.</summary>
    public int PromptTokens { get; }

    /// <summary>Tokens the model wrote in its reply.</summary>
    public int CompletionTokens { get; }

    /// <summary>Time spent generating the reply, excluding the time to load the model.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Generation speed, or 0 when the duration is unknown.</summary>
    public double TokensPerSecond =>
        Duration > TimeSpan.Zero ? CompletionTokens / Duration.TotalSeconds : 0;
}
