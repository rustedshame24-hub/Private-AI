using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>What a rewritten follow-up may not lose or add: what holds for any data, and what the connector file says about its own.</summary>
internal static partial class RestFollowUpCheck
{
    public static IReadOnlyList<RewriteProblem> Problems(RestConnectorDefinition definition, FollowUpRewrite rewrite)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(rewrite);

        var catalog = definition.Catalog;
        var followUp = definition.Texts.FollowUp;
        List<RewriteProblem> added = followUp.AboutEveryone is { } everyone ? [.. AddedCodes(rewrite, everyone)] : [];
        return
        [
            // A code nobody wrote is named once, by the check that can say what it is a code of.
            .. FollowUpCheck.Problems(rewrite, past: !LooksAhead(catalog))
                .Where(problem => added.Count == 0 || problem.Kind != RewriteProblemKind.AddedCondition),
            .. LostWords(rewrite, followUp.Keeps),
            .. added,
        ];
    }

    /// <summary>A month without a year is one still to come where anniversaries can be asked, and otherwise one that was.</summary>
    public static bool LooksAhead(RestCatalog catalog) => catalog.Fields.Any(field => field is RestAnniversaryField);

    /// <summary>The words of the message that say which rows are meant, and that the rewrite does not have.</summary>
    private static IEnumerable<RewriteProblem> LostWords(FollowUpRewrite rewrite, IReadOnlyList<string> words)
    {
        if (words.Count == 0)
        {
            return [];
        }

        var kept = Words(words).Matches(rewrite.Rewritten).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Words(words).Matches(rewrite.Message).Select(match => match.Value).Where(word => !kept.Contains(word)).Select(FollowUpCheck.Lost);
    }

    /// <summary>
    /// A question about everyone that got a code of an earlier message, and then misses everyone else. Something else of it, such
    /// as a period, may still be added.
    /// </summary>
    private static IEnumerable<RewriteProblem> AddedCodes(FollowUpRewrite rewrite, RestAboutEveryone everyone)
    {
        if (!Words(everyone.Words).IsMatch(rewrite.Message))
        {
            return [];
        }

        var written = Code().Matches(rewrite.Message).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Code().Matches(rewrite.Rewritten)
            .Select(match => match.Value)
            .Where(code => !written.Contains(code))
            .Select(code => new RewriteProblem(
                RewriteProblemKind.AddedCondition, $"it adds the {everyone.NeverAdds} \"{code}\" to a question about who: such a question is about everyone"));
    }

    /// <summary>Any of the words, the longest first, so "belum selesai" is read as one and not as "selesai".</summary>
    private static Regex Words(IReadOnlyList<string> words) => new(
        $@"\b(?:{string.Join('|', words.OrderByDescending(word => word.Length).Select(Regex.Escape))})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Letters and digits (B-02), or five digits or more (0098383); dates have at most four digits in a row.
    [GeneratedRegex(@"\b[a-z]+-?\d+\b|\b\d{5,}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Code();
}
