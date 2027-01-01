namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// Rough token count of one message, used to keep prompts, history, passages and tool results inside a small model's
/// context window. Overestimating is safer than overflowing the window: the model server then cuts off the start without a word.
/// </summary>
/// <remarks>
/// Compared with the counts of Ollama for llama3.1:8b and qwen3:8b on 38 texts (2027-01-01): 0.87 to 1.67 of the real number. With
/// three characters per token alone it was 0.34 to 1.67, the lowest for a table of numbers, as qwen3 takes every digit by itself.
/// Correcting it with the real count of the previous answer did worse (0.58): that does not know the table written since.
/// </remarks>
public static class TokenEstimate
{
    // Llama 3's and Qwen3's tokenizers: about 3 characters per token for Indonesian or mixed text (English alone is closer to 4).
    private const double CharactersPerToken = 3.0;

    // Only next to what counts by itself, so what is left are whole words.
    private const double LettersPerToken = 4.0;

    // Chat-template markers the model server adds around every message.
    private const int TokensPerMessage = 4;

    // The text is not equally dense everywhere.
    private const int RoomForTheCut = 10;

    public static int Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return (int)Math.Ceiling(Math.Max(text.Length / CharactersPerToken, InPieces(text))) + TokensPerMessage;
    }

    /// <summary>The beginning of a text, of about this many tokens at most.</summary>
    public static string Cut(string text, int maxTokens)
    {
        var tokens = Of(text);
        return tokens <= maxTokens ? text : $"{text[..(int)((long)text.Length * Math.Max(maxTokens - RoomForTheCut, 1) / tokens)]}…";
    }

    /// <summary>Every digit, every sign, and a space before a digit as a token of its own, next to the letters.</summary>
    private static double InPieces(string text)
    {
        var letters = 0;
        var alone = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsLetter(text[index]))
            {
                letters++;
            }
            else if (!char.IsWhiteSpace(text[index]) || (index + 1 < text.Length && char.IsDigit(text[index + 1])))
            {
                alone++;
            }
        }

        return (letters / LettersPerToken) + alone;
    }
}
