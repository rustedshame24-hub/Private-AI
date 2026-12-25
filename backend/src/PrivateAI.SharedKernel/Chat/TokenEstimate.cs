namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// Rough token count of one message, used to keep prompts, history, passages and tool results inside a small model's
/// context window.
/// </summary>
public static class TokenEstimate
{
    // Rough rule for Llama 3's tokenizer: about 3 characters per token for Indonesian or mixed text
    // (English alone is closer to 4). Overestimating is safer than overflowing the window.
    private const double CharactersPerToken = 3.0;

    // Chat-template markers the model server adds around every message.
    private const int TokensPerMessage = 4;

    public static int Of(string text) =>
        (int)Math.Ceiling(text.Length / CharactersPerToken) + TokensPerMessage;
}
