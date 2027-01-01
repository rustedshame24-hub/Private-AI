using System.Text;
using System.Text.RegularExpressions;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.Summaries;

/// <summary>What code can recognise as wrong with the facts of a summary.</summary>
public enum SummaryProblemKind
{
    Empty,
    MadeUpNumber,
    MadeUpCode,
}

/// <param name="Clause">What is wrong, for the model that wrote it. It may repeat what was said, so it is never logged.</param>
internal sealed record SummaryProblem(SummaryProblemKind Kind, string Clause);

/// <summary>Holds the facts the model wrote for a summary against what they were made from. It cannot tell whether they are right, only what nobody said.</summary>
internal static partial class SummaryCheck
{
    /// <summary>Said to the model, which counts words better than tokens. There is room to be well over it.</summary>
    public const int MaxWords = 80;

    /// <summary>When it only adds to the facts noted before.</summary>
    public const int MaxAddedWords = 40;

    /// <summary>
    /// What the model wrote, without the last lines when it is longer than a summary may be. It writes what it knew first, and what was
    /// told last is mostly still in the messages that fit. Measured, asking again made it no shorter.
    /// </summary>
    public static string Fitting(string written)
    {
        ArgumentNullException.ThrowIfNull(written);

        var lines = written.Trim().Split('\n').ToList();
        while (lines.Count > 0 && TokenEstimate.Of(string.Join('\n', lines)) > SummaryNotes.MaxTokens)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return string.Join('\n', lines).TrimEnd();
    }

    /// <param name="summary">What the model wrote.</param>
    /// <param name="given">What it was given: the messages, and the facts of the summary before this one.</param>
    public static IReadOnlyList<SummaryProblem> Problems(string summary, IReadOnlyList<string> given)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(given);

        if (string.IsNullOrWhiteSpace(summary))
        {
            return [new SummaryProblem(SummaryProblemKind.Empty, "they are empty")];
        }

        var problems = NumbersInText.NotIn(summary, given)
            .Select(number => new SummaryProblem(SummaryProblemKind.MadeUpNumber, $"\"{number}\" is not in the messages"))
            .ToList();
        var known = string.Join(' ', given.Select(Squashed));
        problems.AddRange(Code().Matches(summary)
            .Select(code => code.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(code => !known.Contains(Squashed(code), StringComparison.Ordinal))
            // Its number is a problem already.
            .Where(code => NumbersInText.NotIn(code, given).Count == 0)
            .Select(code => new SummaryProblem(SummaryProblemKind.MadeUpCode, $"\"{code}\" is not in the messages")));
        return problems;
    }

    /// <summary>"M-05", "m 05" and "M05" are the same.</summary>
    internal static string Squashed(string text)
    {
        var letters = new StringBuilder(text.Length);
        foreach (var letter in text.Where(char.IsLetterOrDigit))
        {
            letters.Append(char.ToLowerInvariant(letter));
        }

        return letters.ToString();
    }

    /// <summary>"M-05", "B-001-X" and "4070Ti", but not "ke-3", which counts.</summary>
    [GeneratedRegex(@"\b(?!ke-?[0-9])(?:\p{L}+-?[0-9]+|[0-9]+\p{L}+)(?:-?[\p{L}0-9]+)*\b", RegexOptions.IgnoreCase)]
    internal static partial Regex Code();
}
