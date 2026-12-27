using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// Reads the word lists of a connector file, and which arguments of its tools they and the period belong to. Only what the
/// file itself can tell is checked here; whether the tool has those arguments is known once the system is connected
/// (<see cref="ConnectorToolReview"/>).
/// </summary>
internal static class ConnectorWordsReader
{
    private const string LastMonth = "last";
    private const string NextMonth = "next";

    public static void CheckLists<T>(Dictionary<string, WordListContent?>? lists, StrictJsonFile<T> read)
        where T : class
    {
        foreach (var (name, list) in lists ?? [])
        {
            if (string.IsNullOrWhiteSpace(list?.Label))
            {
                read.Refuse($"words.{name}.label", "is required: what the values are, in the user's words, such as \"status pesanan\".");
            }

            if (list?.Values is not { Count: > 0 } values)
            {
                read.Refuse($"words.{name}.values", "must name at least one value of the system, each with the users' words for it.");
                continue;
            }

            CheckValues($"words.{name}.values", values, read);
        }
    }

    public static void CheckTool<T>(
        string tool, Dictionary<string, string?>? words, PeriodContent? period, Dictionary<string, WordListContent?>? lists, StrictJsonFile<T> read)
        where T : class
    {
        foreach (var (argument, list) in words ?? [])
        {
            if (list is null || lists?.ContainsKey(list) != true)
            {
                read.Refuse($"tools.{tool}.words.{argument}", $"names the list '{list}', which is not one of 'words'.");
            }
        }

        if (period is not null)
        {
            CheckPeriod(tool, words, period, read);
        }
    }

    /// <summary>
    /// What the system does not have must not be a word a list takes for a value: every question about that value would be
    /// answered with "the system does not have this".
    /// </summary>
    public static void CheckNotAvailable<T>(List<string?>? notAvailable, Dictionary<string, WordListContent?>? lists, StrictJsonFile<T> read)
        where T : class
    {
        const string Field = "notAvailable";
        foreach (var word in notAvailable ?? [])
        {
            var key = QueryText.Key(word ?? string.Empty);
            if (key.Length == 0)
            {
                read.Refuse(Field, "has an empty word.");
                continue;
            }

            var taken = (lists ?? [])
                .SelectMany(list => (list.Value?.Values ?? []).Select(value => (List: list.Key, Value: value.Key, Words: value.Value ?? [])))
                .FirstOrDefault(known => known.Words.Append(known.Value).Any(name => QueryText.Key(name ?? string.Empty) == key));
            if (taken.List is not null)
            {
                read.Refuse(Field, $"has the word '{word}', which 'words.{taken.List}' takes for '{taken.Value}'. A question that names it would never be looked up.");
            }
        }
    }

    public static IReadOnlyList<string> NotAvailable(List<string?>? notAvailable) => [.. (notAvailable ?? []).Select(word => word!.Trim())];

    public static IReadOnlyDictionary<string, ConnectorWordList> Words(Dictionary<string, string?>? words, Dictionary<string, WordListContent?>? lists) =>
        words is not { Count: > 0 }
            ? ConnectorToolSettings.NoWords
            : words.ToDictionary(argument => argument.Key, argument => List(lists![argument.Value!]!), StringComparer.Ordinal);

    public static ConnectorPeriod? Period(PeriodContent? period) =>
        period is null
            ? null
            : new ConnectorPeriod(period.From!, period.To!, period.Month == NextMonth ? MonthWithoutYear.Next : MonthWithoutYear.Last);

    private static ConnectorWordList List(WordListContent content) =>
        new(content.Label!.Trim(), [.. content.Values!.Select(value => new KnownValue(value.Key, [.. (value.Value ?? []).Select(word => word!.Trim())]))]);

    private static void CheckValues<T>(string field, Dictionary<string, List<string?>?> values, StrictJsonFile<T> read)
        where T : class
    {
        // What each word means, compared the way a question is: letter case, spaces and dashes aside.
        var meanings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var value in values.Keys)
        {
            if (QueryText.Key(value).Length == 0)
            {
                read.Refuse(field, "has a value without a name.");
                return;
            }

            meanings.TryAdd(QueryText.Key(value), value);
        }

        foreach (var (value, words) in values)
        {
            foreach (var word in words ?? [])
            {
                var key = QueryText.Key(word ?? string.Empty);
                if (key.Length == 0)
                {
                    read.Refuse($"{field}.{value}", "has an empty word.");
                }
                else if (!meanings.TryAdd(key, value) && meanings[key] != value)
                {
                    read.Refuse($"{field}.{value}", $"has the word '{word}', which also means '{meanings[key]}'. A word can only mean one of '{meanings[key]}' and '{value}'.");
                }
            }
        }
    }

    private static void CheckPeriod<T>(string tool, Dictionary<string, string?>? words, PeriodContent period, StrictJsonFile<T> read)
        where T : class
    {
        var field = $"tools.{tool}.period";
        if (string.IsNullOrWhiteSpace(period.From))
        {
            read.Refuse($"{field}.from", "is required: the argument that takes the first day.");
        }

        if (string.IsNullOrWhiteSpace(period.To) || period.To == period.From)
        {
            read.Refuse($"{field}.to", "is required: the argument that takes the last day, another one than 'from'.");
        }

        if (period.Month is not (null or LastMonth or NextMonth))
        {
            read.Refuse($"{field}.month", $"must be '{LastMonth}' or '{NextMonth}': which month is meant when nobody says the year.");
        }

        foreach (var argument in new[] { period.From, period.To }.Distinct().OfType<string>().Where(argument => words?.ContainsKey(argument) == true))
        {
            read.Refuse($"tools.{tool}.words.{argument}", "is a date of 'period', so it cannot have words as well.");
        }
    }
}

/// <summary>A word list as written in the file.</summary>
internal sealed record WordListContent(string? Label, Dictionary<string, List<string?>?>? Values);

/// <summary>A tool's period as written in the file.</summary>
internal sealed record PeriodContent(string? From, string? To, string? Month);
