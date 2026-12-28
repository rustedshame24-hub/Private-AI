using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.Sources.Querying;
using static PrivateAI.Sources.Connectors.Rest.RestFileText;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// Checks 'catalog.fields' of a REST connector file. The kinds are a fixed list; a new one is added here, in
/// <see cref="RestFieldBuilder"/> and in <see cref="RestField"/>.
/// </summary>
/// <param name="lists">Every list of the file; the fields read the catalog's own, or the one that is joined.</param>
internal sealed partial class RestFieldReader(
    CatalogContent catalog, OrderedDictionary<string, DataContent?> lists, Action<string, string> refuse)
{
    public const string Text = "text";
    public const string Category = "category";
    public const string Date = "date";
    public const string YearsSince = "yearsSince";
    public const string YearOf = "yearOf";
    public const string Anniversary = "anniversary";
    public const string After = "after";
    public const string Missing = "missing";
    public const string TimeOfDay = "timeOfDay";
    public const string MinutesPast = "minutesPast";
    public const string Weekday = "weekday";
    public const string WeekOf = "weekOf";
    public const string MonthOf = "monthOf";

    private const int MaxGroupSize = 100;
    private const int DaysOfTheWeek = 7;

    private const string YearsName = "years";

    private static readonly string[] AnyType =
        [RestDataReader.TextType, RestDataReader.DateType, RestDataReader.TimeType, RestDataReader.MonthType, RestDataReader.NumberType];

    /// <summary>Per kind, the types of column it can read (none for a kind that reads another field), and the keys only some kinds have that it may have.</summary>
    private static readonly OrderedDictionary<string, (string[] Reads, string[] Keys)> Kinds = new(StringComparer.Ordinal)
    {
        [Text] = ([RestDataReader.TextType], ["codeColumn", "several", "ignoresAny", "ignoresOnly", "groupLabel"]),
        [Category] = ([RestDataReader.TextType], ["ladder", "dropsPrefix", "aliases", "everyValue"]),
        [Date] = ([RestDataReader.DateType], ["perDay"]),
        [YearsSince] = ([RestDataReader.DateType], ["unit", "groupSize", "firstGroup", "explain", "superlatives"]),
        [YearOf] = ([RestDataReader.DateType], []),
        [Anniversary] = ([RestDataReader.DateType], ["turns"]),
        [After] = ([RestDataReader.TimeType], ["limit", "onlyWhere"]),
        [Missing] = (AnyType, ["onlyWhere"]),
        [TimeOfDay] = ([RestDataReader.TimeType], []),
        [MinutesPast] = ([], ["flag", "unit"]),
        [Weekday] = ([RestDataReader.DateType], ["names"]),
        [WeekOf] = ([RestDataReader.DateType], []),
        [MonthOf] = ([RestDataReader.DateType, RestDataReader.MonthType], []),
    };

    private OrderedDictionary<string, FieldContent?> Fields => catalog.Fields!;

    /// <summary>Whether the field is a number worked out from a column, which a row's line can name as well.</summary>
    public static bool IsWorkedOut(FieldContent? field) => field?.Kind is YearsSince or YearOf;

    /// <summary>Whether the field has a number for a row, so it can be averaged and written with it.</summary>
    public static bool IsNumber(FieldContent? field) => field?.Kind is YearsSince or YearOf or TimeOfDay or MinutesPast;

    /// <summary>Whether a value of the field is one of a few: a filter on it says which rows are meant.</summary>
    public static bool IsChoice(FieldContent? field) => field?.Kind is Category || IsYesOrNo(field);

    public static bool IsYesOrNo(FieldContent? field) => field?.Kind is After or Missing;

    /// <summary>The values a category can only have, by its column or its ladder; empty when any value is possible.</summary>
    public static IReadOnlyList<string> ValuesOf(FieldContent? field, OrderedDictionary<string, ColumnContent?>? columns) =>
        field?.Column is { } column && columns?.GetValueOrDefault(column)?.OneOf is { Count: > 0 } values ? Trimmed(values) : [];

    /// <summary>
    /// A word may only name one field, and none of the tools' own arguments, those of the period included: the model's call would
    /// be read as the other.
    /// </summary>
    public void CheckMeanings()
    {
        var meanings = QuerySpecReader.OwnArguments.ToDictionary(QueryText.Words, argument => $"the argument '{argument}'", StringComparer.Ordinal);
        foreach (var (name, field) in Fields)
        {
            var own = $"the field '{name}'";
            var refused = new HashSet<string>(StringComparer.Ordinal);
            Claim($"catalog.fields.{name}", name, own, refused);
            Claim($"catalog.fields.{name}", field?.Label, own, refused);
            foreach (var word in field?.Words ?? [])
            {
                Claim($"catalog.fields.{name}.words", word, own, refused);
            }
        }

        Claim("catalog.period.from", catalog.Period?.From, "the first day of the period", []);
        Claim("catalog.period.to", catalog.Period?.To, "the last day of the period", []);

        void Claim(string where, string? word, string own, HashSet<string> refused)
        {
            var key = QueryText.Words(word ?? string.Empty);
            if (key.Length > 0 && !meanings.TryAdd(key, own) && meanings[key] != own && refused.Add(key))
            {
                refuse(where, $"has the word '{word}', which also means {meanings[key]}. A word can only mean one of them.");
            }
        }
    }

    public void Check()
    {
        foreach (var (name, field) in Fields)
        {
            Check(name, field);
        }
    }

    private void Check(string name, FieldContent? field)
    {
        var path = $"catalog.fields.{name}";
        if (!ArgumentName().IsMatch(name))
        {
            refuse(path, "must be a name of lowercase letters, digits and '_', starting with a letter: it is an argument of the tools.");
        }

        Require($"{path}.label", field?.Label, "how the field is named in the data's lines.", refuse);
        CheckList($"{path}.words", field?.Words, refuse);
        if (field?.Description is not null && string.IsNullOrWhiteSpace(field.Description))
        {
            refuse($"{path}.description", "must not be empty. Leave it out to not offer the field as an argument.");
        }

        if (field?.Kind is null || !Kinds.TryGetValue(field.Kind, out var kind))
        {
            refuse($"{path}.kind", $"must be one of: {string.Join(", ", Kinds.Keys)}.");
            return;
        }

        foreach (var key in GivenKeys(field).Except(kind.Keys))
        {
            refuse($"{path}.{key}", $"is not used by the kind '{field.Kind}'.");
        }

        if (field.From is not null && field.From != catalog.Join?.Data)
        {
            refuse($"{path}.from", $"names '{field.From}', which is not the list of 'catalog.join'. Leave it out for a column of 'data.{catalog.Data}'.");
            return;
        }

        // Without its columns nothing below can be checked, and that was refused with the data.
        if (lists.GetValueOrDefault(field.From ?? catalog.Data!)?.Columns is not { Count: > 0 } columns)
        {
            return;
        }

        CheckColumn(path, field, kind.Reads, columns);
        if (IsWorkedOut(field) && columns.ContainsKey(name))
        {
            refuse(path, $"has the name of a column, so \"{{{name}}}\" would mean two things. Give one of them another name.");
        }

        CheckKind(path, field, columns);
    }

    private void CheckColumn(string path, FieldContent field, string[] reads, OrderedDictionary<string, ColumnContent?> columns)
    {
        if (reads.Length > 0)
        {
            CheckColumn($"{path}.column", field.Column, columns, reads);
        }
        else if (field.Column is not null)
        {
            refuse($"{path}.column", $"is not used by the kind '{field.Kind}'.");
        }
    }

    private void CheckKind(string path, FieldContent field, OrderedDictionary<string, ColumnContent?> columns)
    {
        switch (field.Kind)
        {
            case Text:
                CheckText(path, field, columns);
                break;
            case Category:
                CheckCategory(path, field, columns);
                break;
            case YearsSince:
                CheckYearsSince(path, field);
                break;
            case Anniversary:
                CheckTemplate($"{path}.turns", field.Turns, "how the n-th return is written, such as \"ke-{years}\"", [YearsName], refuse);
                if (field.Turns is not null && !field.Turns.Contains($"{{{YearsName}}}", StringComparison.Ordinal))
                {
                    refuse($"{path}.turns", $"must name {{{YearsName}}}: which return it is.");
                }

                break;
            case After:
                if (!TimeOnly.TryParseExact(field.Limit, RestFieldBuilder.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                {
                    refuse($"{path}.limit", $"must be a time of day written as {RestFieldBuilder.TimeFormat}; exactly that time is not after it.");
                }

                CheckOnlyWhere($"{path}.onlyWhere", field.OnlyWhere, columns);
                break;
            case Missing:
                CheckOnlyWhere($"{path}.onlyWhere", field.OnlyWhere, columns);
                break;
            case MinutesPast:
                Require($"{path}.unit", field.Unit, "what is written after the number, such as \"menit\".", refuse);
                if (field.Flag is null || Fields.GetValueOrDefault(field.Flag)?.Kind != After)
                {
                    refuse($"{path}.flag", $"must name a field of the kind '{After}': its column and limit are used.");
                }

                break;
            case Weekday:
                CheckList($"{path}.names", field.Names, refuse);
                if (field.Names?.Count != DaysOfTheWeek)
                {
                    refuse($"{path}.names", "must be the names of the seven days, Monday first.");
                }

                break;
        }
    }

    private void CheckText(string path, FieldContent field, OrderedDictionary<string, ColumnContent?> columns)
    {
        if (field.CodeColumn is not null)
        {
            CheckColumn($"{path}.codeColumn", field.CodeColumn, columns, [RestDataReader.TextType]);
        }

        CheckListNames($"{path}.ignoresAny", field.IgnoresAny);
        CheckListNames($"{path}.ignoresOnly", field.IgnoresOnly);
        if (field.GroupLabel is null)
        {
            return;
        }

        CheckTemplate($"{path}.groupLabel", field.GroupLabel, "how a group is written", [.. columns.Keys], refuse);
        if (field.CodeColumn is null)
        {
            refuse($"{path}.groupLabel", "needs 'codeColumn': rows are counted per code, as two of them can have the same text.");
        }
    }

    private void CheckCategory(string path, FieldContent field, OrderedDictionary<string, ColumnContent?> columns)
    {
        CheckList($"{path}.ladder", field.Ladder, refuse);
        CheckList($"{path}.dropsPrefix", field.DropsPrefix, refuse);
        CheckList($"{path}.everyValue", field.EveryValue, refuse);
        var known = ValuesOf(field, columns);
        foreach (var (alias, values) in field.Aliases ?? [])
        {
            if (values is not { Count: > 0 } || values.Any(string.IsNullOrWhiteSpace))
            {
                refuse($"{path}.aliases.{alias}", "must name the value or values it stands for.");
            }
            else if (known.Count > 0 && Trimmed(values).Except(known).ToList() is { Count: > 0 } unknown)
            {
                refuse($"{path}.aliases.{alias}", $"names {string.Join(", ", unknown)}. The column only has: {string.Join(", ", known)}.");
            }
        }
    }

    private void CheckYearsSince(string path, FieldContent field)
    {
        Require($"{path}.unit", field.Unit, "what is written after the number, such as \"tahun\".", refuse);
        CheckList($"{path}.superlatives", field.Superlatives, refuse);
        if (field.GroupSize is < 1 or > MaxGroupSize)
        {
            refuse($"{path}.groupSize", $"must be 1 to {MaxGroupSize}: how many years are counted together.");
        }

        if (field.FirstGroup is < 0)
        {
            refuse($"{path}.firstGroup", "must be 0 or more: the first year that is counted, also without rows.");
        }

        if (field.Explain is not null)
        {
            CheckTemplate($"{path}.explain", field.Explain, "how the number is worked out", [RestDates.Today], refuse);
        }
    }

    /// <summary>One column with one value. More would make the file a language of its own.</summary>
    private void CheckOnlyWhere(string path, OrderedDictionary<string, string?>? where, OrderedDictionary<string, ColumnContent?> columns)
    {
        if (where is null)
        {
            return;
        }

        if (where.Count != 1)
        {
            refuse(path, "must be one column with one value, such as { \"status\": \"Selesai\" }.");
            return;
        }

        var (name, value) = where.First();
        if (columns.GetValueOrDefault(name) is not { Type: RestDataReader.TextType } column)
        {
            refuse(path, $"names '{name}', which is not a '{RestDataReader.TextType}' column of the same list.");
        }
        else if (string.IsNullOrWhiteSpace(value) || (column.OneOf is { Count: > 0 } known && !known.Contains(value.Trim())))
        {
            refuse(path, $"has '{value}' for '{name}', which the column never has.");
        }
    }

    private void CheckColumn(string path, string? column, OrderedDictionary<string, ColumnContent?> columns, string[] reads)
    {
        if (column is null || !columns.TryGetValue(column, out var described))
        {
            refuse(path, $"must be one of the columns: {string.Join(", ", columns.Keys)}.");
        }
        else if (!reads.Contains(described?.Type))
        {
            refuse(path, $"names '{column}', which must be of the type {string.Join(" or ", reads.Select(type => $"'{type}'"))}.");
        }
    }

    private void CheckListNames(string path, List<string?>? names)
    {
        foreach (var name in (names ?? []).Where(name => name is null || catalog.WordLists?.ContainsKey(name) != true))
        {
            refuse(path, $"names the list '{name}', which is not one of 'catalog.wordLists'.");
        }
    }

    private static IEnumerable<string> GivenKeys(FieldContent field)
    {
        (string Key, bool IsGiven)[] keys =
        [
            ("codeColumn", field.CodeColumn is not null),
            ("several", field.Several is not null),
            ("ignoresAny", field.IgnoresAny is not null),
            ("ignoresOnly", field.IgnoresOnly is not null),
            ("groupLabel", field.GroupLabel is not null),
            ("ladder", field.Ladder is not null),
            ("dropsPrefix", field.DropsPrefix is not null),
            ("aliases", field.Aliases is not null),
            ("everyValue", field.EveryValue is not null),
            ("perDay", field.PerDay is not null),
            ("unit", field.Unit is not null),
            ("groupSize", field.GroupSize is not null),
            ("firstGroup", field.FirstGroup is not null),
            ("explain", field.Explain is not null),
            ("superlatives", field.Superlatives is not null),
            ("turns", field.Turns is not null),
            ("limit", field.Limit is not null),
            ("onlyWhere", field.OnlyWhere is not null),
            ("flag", field.Flag is not null),
            ("names", field.Names is not null),
        ];
        return keys.Where(key => key.IsGiven).Select(key => key.Key);
    }

    /// <summary>A name the model can be offered as an argument.</summary>
    [GeneratedRegex(@"\A[a-z][a-z0-9_]*\z", RegexOptions.CultureInvariant)]
    public static partial Regex ArgumentName();
}
