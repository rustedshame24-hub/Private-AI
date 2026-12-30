using PrivateAI.SharedKernel.Questions;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors;

/// <summary>Which values of a word list a text names, in the users' words or the system's own.</summary>
/// <param name="Values">What it names, in the list's order; more than one when it names several, or fits several.</param>
/// <param name="InFull">
/// Whether a whole expression of the list is there ("Kompresor Udara"), not only a word that belongs to it ("kompresor").
/// </param>
/// <param name="Denied">The values it says it does not mean: "belum selesai", "selain M-07".</param>
/// <param name="Covered">Which words of the text the list explains: its expressions, and the "belum" that denies one.</param>
internal sealed record WordMentions(
    IReadOnlyList<KnownValue> Values, bool InFull, IReadOnlyList<KnownValue> Denied, IReadOnlySet<int> Covered)
{
    // Shorter ones, such as the "A" of "Conveyor A", are found everywhere.
    private const int MinLetters = 3;

    public static WordMentions Find(ConnectorWordList list, QuestionText text)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(text);

        var (places, covered) = InFullIn(list, text);
        var inFull = places.Count > 0;
        if (!inFull)
        {
            places = InPartIn(list, text);
        }

        var denials = places.Select(place => (place.Value, By: text.DenialOf(place.Start, covered))).Where(denial => denial.By is not null).ToList();
        var denied = denials.Select(denial => denial.Value).ToHashSet();
        var named = places.Select(place => place.Value).ToHashSet();
        return new WordMentions(
            [.. list.Values.Where(named.Contains)],
            inFull,
            [.. list.Values.Where(denied.Contains)],
            covered.Concat(places.Select(place => place.Start)).Concat(denials.Select(denial => denial.By!.Value)).ToHashSet());
    }

    /// <summary>
    /// The whole expressions, the longest first, so "belum dikerjakan" is one expression and not a denied "dikerjakan".
    /// </summary>
    private static (List<(KnownValue Value, int Start)> Places, HashSet<int> Covered) InFullIn(ConnectorWordList list, QuestionText text)
    {
        var places = new List<(KnownValue Value, int Start)>();
        var covered = new HashSet<int>();
        var expressions = list.Values
            .SelectMany(known => Expressions(known).Select(expression => (Known: known, Expression: expression)))
            .OrderByDescending(entry => entry.Expression.Length);
        foreach (var (known, expression) in expressions)
        {
            foreach (var start in text.PlacesOf(expression))
            {
                var indexes = Enumerable.Range(start, expression.Length).ToList();
                if (!indexes.Any(covered.Contains))
                {
                    covered.UnionWith(indexes);
                    places.Add((known, start));
                }
            }
        }

        return (places, covered);
    }

    /// <summary>
    /// The values that share the most words with the text, typing mistakes aside: "komprsor" is M-07, and "mesin injeksi" is
    /// both injection machines. The words of the list's label are left out: "mesin" is in the name of every machine.
    /// </summary>
    /// <remarks>
    /// A yes-or-no filter has no values to tell apart, so a part of its words proves nothing: "jadwal minggu depan" is not
    /// "lewat jadwal". There every word has to be found.
    /// </remarks>
    private static List<(KnownValue Value, int Start)> InPartIn(ConnectorWordList list, QuestionText text)
    {
        var label = list.IsYesOrNo ? [] : new QuestionText(list.Label).Words.ToHashSet(StringComparer.Ordinal);
        var shared = list.Values
            .Select(known => (Value: known, Places: Expressions(known)
                .Select(expression => expression.Words
                    .Where(word => word.Length >= MinLetters && !word.Any(char.IsDigit) && !label.Contains(word) && !QuestionText.IsFiller(word))
                    .Select(text.PlaceOfLike)
                    .ToList())
                .Where(places => !list.IsYesOrNo || !places.Contains(QuestionText.Nowhere))
                .Select(places => places.Where(place => place != QuestionText.Nowhere).ToList())
                .MaxBy(places => places.Count) ?? []))
            .ToList();
        var most = shared.Max(entry => entry.Places.Count);
        return most == 0 ? [] : [.. shared.Where(entry => entry.Places.Count == most).Select(entry => (entry.Value, entry.Places.Min()))];
    }

    private static IEnumerable<QuestionText> Expressions(KnownValue known) => known.Words.Append(known.Value).Select(words => new QuestionText(words));
}
