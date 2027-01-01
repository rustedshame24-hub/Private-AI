using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.Summaries;

/// <summary>A summary as the model reads it, in place of the messages that do not fit.</summary>
internal static class SummaryNotes
{
    /// <summary>The most it takes of what the model can see.</summary>
    public const int MaxTokens = 300;

    /// <summary>The facts as they were, and under them the lines that are not there yet, as many as fit.</summary>
    public static string Add(string facts, string added)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(added);

        var lines = facts.Split('\n');
        var known = lines.Select(SummaryCheck.Squashed).ToHashSet(StringComparer.Ordinal);
        return SummaryCheck.Fitting(string.Join('\n', [.. lines, .. added.Split('\n').Where(line => known.Add(SummaryCheck.Squashed(line)))]));
    }

    /// <summary>
    /// The facts, then the latest questions for which there is room; <c>null</c> when there is nothing to say.
    /// </summary>
    public static string? Write(HistorySummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        if (summary.IsEmpty)
        {
            return null;
        }

        var notes = summary.Facts;
        for (var count = 1; count <= summary.Asked.Count; count++)
        {
            var asked = ChatPrompts.Summary.Write("also asked", ("questions", string.Join("; ", summary.Asked.TakeLast(count))));
            var longer = summary.Facts.Length == 0 ? asked : $"{summary.Facts}\n{asked}";
            if (TokenEstimate.Of(longer) > MaxTokens)
            {
                break;
            }

            notes = longer;
        }

        return ChatPrompts.Summary.Write("in the conversation", ("notes", notes));
    }
}
