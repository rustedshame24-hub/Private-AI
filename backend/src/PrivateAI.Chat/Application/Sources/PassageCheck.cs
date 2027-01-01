using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>A text the model was given to answer from and may cite as [<paramref name="Number"/>].</summary>
internal sealed record CitedText(int Number, string Text)
{
    public static CitedText Of(MessageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return new(source.Number, string.Create(CultureInfo.InvariantCulture, $"{source.Text}\n{source.FileName}\n{source.PageNumber}"));
    }

    public static CitedText Of(ConversationExcerpt excerpt)
    {
        ArgumentNullException.ThrowIfNull(excerpt);

        return new(excerpt.Conversation.Number, excerpt.Text);
    }
}

/// <summary>
/// Holds an answer against the passages of documents, or the excerpts of conversations, that it cites. The instructions ask the model to copy numbers and to cite
/// what it used, but measured with llama3.1:8b it now and then writes another number.
/// </summary>
internal static partial class PassageCheck
{
    /// <param name="answer">The whole answer.</param>
    /// <param name="given">The texts the model was given, numbered 1, 2, 3.</param>
    /// <param name="question">What was asked; its numbers may be repeated.</param>
    public static MessageCheck Of(string answer, IReadOnlyList<CitedText> given, string question)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(given);
        ArgumentNullException.ThrowIfNull(question);

        var cited = Citation().Matches(answer)
            .SelectMany(match => Digits().Matches(match.Value))
            .Select(number => int.TryParse(number.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : int.MaxValue)
            .ToHashSet();
        var read = given.Where(text => cited.Contains(text.Number)).ToList();
        var known = (read.Count > 0 ? read : given).Select(text => text.Text).Append(question);
        return new MessageCheck(
            NumbersInText.NotIn(Citation().Replace(answer, " "), known),
            [.. cited.Where(number => number < 1 || number > given.Count).Order()]);
    }

    /// <summary>"[1]" and "[1, 2]".</summary>
    [GeneratedRegex(@"\[\s*[0-9]+(?:\s*,\s*[0-9]+)*\s*\]")]
    private static partial Regex Citation();

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Digits();
}
