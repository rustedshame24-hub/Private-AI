using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Querying;

/// <summary>
/// Turns the arguments a model sent into a <see cref="QuerySpec{T}"/>, using the catalog's field names and synonyms.
/// Values are read as the user wrote them; made-up values ("semua", "-", a parameter's own name) count as not given,
/// an unknown argument is ignored with a note, and a value that cannot be read is refused with the choices, which the
/// model passes on (there is no second round to fix arguments).
/// </summary>
internal static partial class QuerySpecReader
{
    public const string SortArgument = "urut";
    public const string LimitArgument = "teratas";
    public const string GroupArgument = "per";
    public const string MeasureArgument = "hitung";
    public const string ChartArgument = "jenis";

    /// <summary>The choices for hitung, as descriptions and errors name them.</summary>
    public const string MeasureChoices = "jumlah, rata-rata <field>, tertua, termuda, terlama, terbaru";

    /// <summary>The choices for jenis.</summary>
    public const string ChartChoices = "pie, bar";

    // Other names models use for the limit.
    private static readonly HashSet<string> LimitAliases = new(StringComparer.Ordinal) { LimitArgument, "jumlah", "limit", "top" };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["satu"] = 1, ["dua"] = 2, ["tiga"] = 3, ["empat"] = 4, ["lima"] = 5,
        ["enam"] = 6, ["tujuh"] = 7, ["delapan"] = 8, ["sembilan"] = 9, ["sepuluh"] = 10,
    };

    private static readonly string[] AverageWords = ["rata", "rata-rata", "rerata", "average", "avg", "mean"];
    // Percentages come with every count, so "persentase" is a count too (measured with qwen3:8b, 1 of 2).
    private static readonly string[] CountWords =
        ["jumlah", "count", "banyak", "berapa", "total", "hitung", "jumlah karyawan", "persen", "persentase", "prosentase", "percent", "percentage", "%"];
    private static readonly string[] PieWords = ["pie", "pai", "lingkaran", "donut"];
    private static readonly string[] BarWords = ["bar", "batang", "kolom", "column", "histogram", "chart", "grafik", "diagram", "graph", "bagan"];

    /// <summary>The query the arguments ask for, or null with <paramref name="error"/> saying what to fix.</summary>
    public static QuerySpec<T>? TryRead<T>(FieldCatalog<T> catalog, IReadOnlyDictionary<string, string> arguments, out string? error)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(arguments);

        error = null;
        var filters = new List<FilterText<T>>();
        var notes = new List<string>();
        SortOrder<T>? sort = null;
        int? limit = null;
        List<Field<T>> groupBy = [];
        var measure = new Measure<T>(MeasureKind.Count, null);
        ChartKind? chart = null;

        foreach (var (name, raw) in arguments)
        {
            var value = raw.Trim();
            if (value.Length == 0 || QueryText.IsPlaceholder(value))
            {
                continue;
            }

            var argument = QueryText.Words(name);
            switch (argument)
            {
                case SortArgument:
                    sort = ReadSort(catalog, value, out error);

                    // "masa kerja >2" in urut is a filter too (measured with qwen3:8b, 1 of 2: for "siapa karyawan yng
                    // kerja sudah lebih 2 tahun"). Only a number field: a date or a year may hold digits of its own.
                    if (sort?.Field is NumberField<T> numeric && NumberRange.Parse(value) is { } range && range.Min != range.Max)
                    {
                        filters.Add(new FilterText<T>(numeric, value));
                    }

                    break;
                case GroupArgument:
                    groupBy = ReadGroups(catalog, value, out error);
                    break;
                case MeasureArgument:
                    measure = ReadMeasure(catalog, value, out error) ?? measure;
                    break;
                case ChartArgument:
                    chart = ReadChart(value, out error);
                    break;
                case var _ when LimitAliases.Contains(argument):
                    limit = ReadLimit(value);
                    if (limit is null)
                    {
                        notes.Add($"'{name}' must be a whole number; '{value}' was ignored, so every match is listed.");
                    }

                    break;
                default:
                    if (catalog.ForArgument(name) is not { } field)
                    {
                        notes.Add($"'{name}' is not a filter and was ignored. The filters are: {catalog.Names(_ => true)}.");
                    }
                    else if (!NamesAField(catalog, field, value))
                    {
                        filters.Add(new FilterText<T>(field, value));
                    }

                    break;
            }

            if (error is not null)
            {
                return null;
            }
        }

        // A chart needs groups. Without per, the field the data was narrowed by is meant: "bikin chart karyawan yang
        // umurnya di atas 30" (a follow-up as rewritten by qwen3:8b, 1 of 2) is a chart per umur.
        if (chart is not null && groupBy.Count == 0 && filters.Select(filter => filter.Field).FirstOrDefault(field => field.CanGroup) is { } narrowed)
        {
            groupBy = [narrowed];
            notes.Add($"No '{GroupArgument}' was given for the chart, so it is per {narrowed.Label}, the field the question narrows.");
        }

        // "rata-rata umur per dept, umur" groups by the very number it averages; the average per dept is meant
        // (measured with qwen3:8b, 1 of 2).
        if (groupBy.Count == 2 && measure.Field is { } measured && groupBy.Contains(measured))
        {
            groupBy = [.. groupBy.Where(field => field != measured)];
        }

        return new QuerySpec<T>(WithoutRepeats(filters), sort, limit, groupBy, measure, chart, notes);
    }

    /// <summary>
    /// A value that names a field rather than a value of it: dept = "departemen", dept = "per departemen" (measured
    /// with the attendance tools: a model sends the split as a filter too), and tahun_masuk = "tanggal masuk" for
    /// "... beserta lulusan, tanggal masuk dan alamatnya" (measured with qwen3:8b, 1 of 2: the tool failed and the
    /// model then made up employees).
    /// </summary>
    private static bool NamesAField<T>(FieldCatalog<T> catalog, Field<T> field, string value)
    {
        if (field.Ignores(value))
        {
            return true;
        }

        var words = QueryText.Words(value);
        if (words.StartsWith("per ", StringComparison.Ordinal))
        {
            words = words[4..];
        }

        return catalog.Fields.Any(any => any.Words.Contains(words, StringComparer.Ordinal));
    }

    /// <summary>
    /// A model sometimes repeats a value in a free-text field (karyawan = dept = "Gudang"), which finds nobody: the
    /// free-text copy is dropped.
    /// </summary>
    private static List<FilterText<T>> WithoutRepeats<T>(List<FilterText<T>> filters)
    {
        var categoryValues = filters.Where(filter => filter.Field is CategoryField<T>)
            .Select(filter => QueryText.Key(filter.Text))
            .ToHashSet(StringComparer.Ordinal);
        return [.. filters.Where(filter => filter.Field is not TextField<T> || !categoryValues.Contains(QueryText.Key(filter.Text)))];
    }

    private static SortOrder<T>? ReadSort<T>(FieldCatalog<T> catalog, string value, out string? error)
    {
        error = null;
        if ((catalog.Find(value) ?? catalog.FieldOfSuperlative(value)) is { } field)
        {
            return new SortOrder<T>(field, field.ReadsHighFirst(value) ?? false);
        }

        error = $"'{SortArgument}' must name what to sort by ({catalog.Names(_ => true)}), with a word such as terlama, terbaru, tertua or termuda (got '{value}').";
        return null;
    }

    private static int? ReadLimit(string value)
    {
        var words = QueryText.Words(value);
        if (Digits().Match(words) is { Success: true } digits && int.TryParse(digits.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return number > 0 ? number : null;
        }

        return words.Split(' ').Select(word => NumberWords.TryGetValue(word, out var named) ? named : (int?)null).FirstOrDefault(named => named is not null);
    }

    private static List<Field<T>> ReadGroups<T>(FieldCatalog<T> catalog, string value, out string? error)
    {
        error = null;
        var words = QueryText.Words(value);
        var groups = new List<Field<T>>();
        foreach (var part in GroupSeparator().Split(words).Select(part => part.Trim()).Where(part => part.Length > 0))
        {
            if (catalog.ForArgument(part) is not { CanGroup: true } field)
            {
                error = $"'{GroupArgument}' must be one or two of: {catalog.Names(field => field.CanGroup)} (got '{value}').";
                return [];
            }

            if (!groups.Contains(field))
            {
                groups.Add(field);
            }
        }

        if (groups.Count > 2)
        {
            error = $"'{GroupArgument}' can count per at most two fields (got '{value}').";
            return [];
        }

        return groups;
    }

    private static Measure<T>? ReadMeasure<T>(FieldCatalog<T> catalog, string value, out string? error)
    {
        error = null;
        var words = QueryText.Words(value);
        var field = catalog.Find(words) as NumberField<T> ?? catalog.FieldOfSuperlative(words) as NumberField<T>;
        if (SortWords.HasAny(words, AverageWords) || words.StartsWith("rata", StringComparison.Ordinal))
        {
            if (field is not null)
            {
                return new Measure<T>(MeasureKind.Average, field);
            }

            error = $"'{MeasureArgument}' rata-rata needs a number: {catalog.Names(numeric => numeric is NumberField<T>)} (got '{value}').";
            return null;
        }

        if (field?.ReadsHighFirst(words) is { } highFirst)
        {
            return new Measure<T>(highFirst ? MeasureKind.Highest : MeasureKind.Lowest, field);
        }

        if (SortWords.HasAny(words, CountWords))
        {
            return new Measure<T>(MeasureKind.Count, null);
        }

        error = $"'{MeasureArgument}' must be one of {MeasureChoices} (got '{value}').";
        return null;
    }

    private static ChartKind? ReadChart(string value, out string? error)
    {
        error = null;
        var words = QueryText.Words(value);
        if (SortWords.HasAny(words, PieWords))
        {
            return ChartKind.Pie;
        }

        if (SortWords.HasAny(words, BarWords))
        {
            return ChartKind.Bar;
        }

        error = $"'{ChartArgument}' must be one of {ChartChoices} (got '{value}').";
        return null;
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"\s*(?:,|;|/|&|\+|\bdan\b|\band\b|\batau\b|\bper\b|\bx\b)\s*")]
    private static partial Regex GroupSeparator();
}
