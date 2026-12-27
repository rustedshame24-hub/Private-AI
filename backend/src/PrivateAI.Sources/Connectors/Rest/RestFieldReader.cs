using System.Text.RegularExpressions;
using PrivateAI.Sources.Querying;
using static PrivateAI.Sources.Connectors.Rest.RestFileText;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Reads 'catalog.fields' of a REST connector file. The kinds are a fixed list; a new one is added here and in <see cref="RestField"/>.</summary>
internal static partial class RestFieldReader
{
    private const string Text = "text";
    private const string Category = "category";
    private const string Date = "date";
    private const string YearsSince = "yearsSince";
    private const string YearOf = "yearOf";
    private const string Anniversary = "anniversary";

    private const int MaxGroupSize = 100;

    private const string TodayName = "today";
    private const string YearsName = "years";

    /// <summary>Per kind, whether it reads a date, and the keys only some kinds have that it may have.</summary>
    private static readonly Dictionary<string, (bool ReadsDate, string[] Keys)> Kinds = new(StringComparer.Ordinal)
    {
        [Text] = (false, ["codeColumn", "several", "ignoresAny", "ignoresOnly"]),
        [Category] = (false, ["ladder", "dropsPrefix"]),
        [Date] = (true, []),
        [YearsSince] = (true, ["unit", "groupSize", "firstGroup", "explain", "superlatives"]),
        [YearOf] = (true, []),
        [Anniversary] = (true, ["turns"]),
    };

    /// <summary>Whether the field is a number worked out from a column, which a row's line can name as well.</summary>
    public static bool IsWorkedOut(FieldContent? field) => field?.Kind is YearsSince or YearOf;

    /// <summary>A word may only name one field, and none of the tools' own arguments: the model's call would be read as the other.</summary>
    public static void CheckMeanings(OrderedDictionary<string, FieldContent?> fields, Action<string, string> refuse)
    {
        var meanings = QuerySpecReader.OwnArguments.ToDictionary(QueryText.Words, argument => $"the argument '{argument}'", StringComparer.Ordinal);
        foreach (var (name, field) in fields)
        {
            var own = $"the field '{name}'";
            var refused = new HashSet<string>(StringComparer.Ordinal);
            Claim($"catalog.fields.{name}", name);
            Claim($"catalog.fields.{name}", field?.Label);
            foreach (var word in field?.Words ?? [])
            {
                Claim($"catalog.fields.{name}.words", word);
            }

            void Claim(string where, string? word)
            {
                var key = QueryText.Words(word ?? string.Empty);
                if (key.Length > 0 && !meanings.TryAdd(key, own) && meanings[key] != own && refused.Add(key))
                {
                    refuse(where, $"has the word '{word}', which also means {meanings[key]}. A word can only mean one of them.");
                }
            }
        }
    }

    public static void Check(
        string name,
        FieldContent? field,
        OrderedDictionary<string, string?> columns,
        OrderedDictionary<string, List<string?>?>? wordLists,
        Action<string, string> refuse)
    {
        var path = $"catalog.fields.{name}";
        if (!FieldName().IsMatch(name))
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

        CheckColumn($"{path}.column", field.Column, columns, kind.ReadsDate, refuse);
        if (IsWorkedOut(field) && columns.ContainsKey(name))
        {
            refuse(path, $"has the name of a column, so \"{{{name}}}\" would mean two things. Give one of them another name.");
        }

        if (field.CodeColumn is not null)
        {
            CheckColumn($"{path}.codeColumn", field.CodeColumn, columns, readsDate: false, refuse);
        }

        CheckListNames($"{path}.ignoresAny", field.IgnoresAny, wordLists, refuse);
        CheckListNames($"{path}.ignoresOnly", field.IgnoresOnly, wordLists, refuse);
        CheckKind(path, field, refuse);
    }

    private static void CheckKind(string path, FieldContent field, Action<string, string> refuse)
    {
        switch (field.Kind)
        {
            case Category:
                CheckList($"{path}.ladder", field.Ladder, refuse);
                if (field.DropsPrefix is not null && string.IsNullOrWhiteSpace(field.DropsPrefix))
                {
                    refuse($"{path}.dropsPrefix", "must not be empty. Leave it out when users write nothing before a value.");
                }

                break;
            case YearsSince:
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
                    CheckTemplate($"{path}.explain", field.Explain, "how the number is worked out", [TodayName], refuse);
                }

                break;
            case Anniversary:
                CheckTemplate($"{path}.turns", field.Turns, "how the n-th return is written, such as \"ke-{years}\"", [YearsName], refuse);
                if (field.Turns is not null && !field.Turns.Contains($"{{{YearsName}}}", StringComparison.Ordinal))
                {
                    refuse($"{path}.turns", $"must name {{{YearsName}}}: which return it is.");
                }

                break;
        }
    }

    private static void CheckColumn(
        string path, string? column, OrderedDictionary<string, string?> columns, bool readsDate, Action<string, string> refuse)
    {
        if (column is null || !columns.TryGetValue(column, out var type))
        {
            refuse(path, $"must be one of the columns: {string.Join(", ", columns.Keys)}.");
        }
        else if (RestConnectorReader.IsDate(type) != readsDate)
        {
            refuse(path, $"names '{column}', which {(readsDate ? "is not a date" : "is a date")}.");
        }
    }

    private static void CheckListNames(
        string path, List<string?>? names, OrderedDictionary<string, List<string?>?>? wordLists, Action<string, string> refuse)
    {
        foreach (var name in (names ?? []).Where(name => name is null || wordLists?.ContainsKey(name) != true))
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
            ("ladder", field.Ladder is not null),
            ("dropsPrefix", field.DropsPrefix is not null),
            ("unit", field.Unit is not null),
            ("groupSize", field.GroupSize is not null),
            ("firstGroup", field.FirstGroup is not null),
            ("explain", field.Explain is not null),
            ("superlatives", field.Superlatives is not null),
            ("turns", field.Turns is not null),
        ];
        return keys.Where(key => key.IsGiven).Select(key => key.Key);
    }

    public static RestField Build(string name, FieldContent field, OrderedDictionary<string, List<string?>?>? wordLists)
    {
        var (label, column, words, description) = (field.Label!.Trim(), field.Column!, Trimmed(field.Words), field.Description?.Trim());
        return field.Kind switch
        {
            Text => new RestTextField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description,
                CodeColumn = field.CodeColumn,
                Several = field.Several ?? false,
                IgnoresAny = Listed(field.IgnoresAny),
                IgnoresOnly = Listed(field.IgnoresOnly),
            },
            Category => new RestCategoryField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description,
                Ladder = Trimmed(field.Ladder),
                DropsPrefix = field.DropsPrefix?.Trim(),
            },
            Date => new RestDateField { Name = name, Label = label, Column = column, Words = words, Description = description },
            YearsSince => new RestYearsSinceField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description,
                Unit = field.Unit!.Trim(),
                GroupSize = field.GroupSize ?? 1,
                FirstGroup = field.FirstGroup,
                Explain = field.Explain is null ? null : Template(field.Explain),
                Superlatives = Trimmed(field.Superlatives),
            },
            YearOf => new RestYearOfField { Name = name, Label = label, Column = column, Words = words, Description = description },
            Anniversary => new RestAnniversaryField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description,
                Turns = Template(field.Turns),
            },
            _ => throw new InvalidOperationException($"The kind '{field.Kind}' was checked but cannot be built."),
        };

        IReadOnlyList<string> Listed(List<string?>? lists) => [.. (lists ?? []).SelectMany(list => Trimmed(wordLists![list!]))];
    }

    [GeneratedRegex(@"\A[a-z][a-z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex FieldName();
}
