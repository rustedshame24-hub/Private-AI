using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>
/// Holds an answer from the documents against the passages it cites. The instructions ask the model to copy numbers and to cite
/// what it used, but measured with llama3.1:8b it now and then writes another number.
/// </summary>
internal static partial class PassageCheck
{
    /// <param name="answer">The whole answer.</param>
    /// <param name="sources">The passages the model was given.</param>
    /// <param name="question">What was asked; its numbers may be repeated.</param>
    public static MessageCheck Of(string answer, IReadOnlyList<MessageSource> sources, string question)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(question);

        var cited = Citation().Matches(answer)
            .SelectMany(match => Digits().Matches(match.Value))
            .Select(number => int.TryParse(number.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : int.MaxValue)
            .ToHashSet();
        var read = sources.Where(source => cited.Contains(source.Number)).ToList();
        var known = (read.Count > 0 ? read : sources)
            .SelectMany(source => new[] { source.Text, source.FileName, source.PageNumber?.ToString(CultureInfo.InvariantCulture) ?? "" })
            .Append(question)
            .SelectMany(NumbersInText.Read)
            .SelectMany(number => number.Values)
            .ToHashSet();
        var said = ListNumber().Replace(Citation().Replace(answer, " "), "");
        return new MessageCheck(
            [.. NumbersInText.Read(said)
                .Where(number => !number.IsLoose && !number.Values.Any(known.Contains))
                .Select(number => number.Text)
                .Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. cited.Where(number => number < 1 || number > sources.Count).Order()]);
    }

    /// <summary>"[1]" and "[1, 2]".</summary>
    [GeneratedRegex(@"\[\s*[0-9]+(?:\s*,\s*[0-9]+)*\s*\]")]
    private static partial Regex Citation();

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Digits();

    /// <summary>"1. Matikan mesin": counts the lines, says nothing.</summary>
    [GeneratedRegex(@"^[ \t*-]*[0-9]{1,2}[.)](?=\s)", RegexOptions.Multiline)]
    private static partial Regex ListNumber();
}
