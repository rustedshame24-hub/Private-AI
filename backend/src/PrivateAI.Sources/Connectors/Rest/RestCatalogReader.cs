using PrivateAI.SharedKernel.Tables;
using static PrivateAI.Sources.Connectors.Rest.RestFileText;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Reads 'catalog' of a REST connector file: what the rows are, and what can be asked about them.</summary>
internal static class RestCatalogReader
{
    private const int MaxRows = 500;
    private const int MaxTokensPerRow = 1000;

    // How a text names the limit of a field: "{terlambat.limit}".
    private const string LimitName = ".limit";

    public static void Check(CatalogContent? catalog, OrderedDictionary<string, DataContent?>? data, Action<string, string> refuse)
    {
        if (catalog is null)
        {
            refuse("catalog", "is required: what the rows are, and what can be asked about them.");
            return;
        }

        CheckWords(catalog, refuse);
        CheckLimits(catalog.Limits, refuse);
        if (catalog.Fields is not { Count: > 0 } fields)
        {
            refuse("catalog.fields", "must name at least one field that can be asked about.");
            return;
        }

        if (catalog.ItemField is { } itemField && !fields.ContainsKey(itemField))
        {
            refuse("catalog.itemField", $"names '{itemField}', which is not one of 'catalog.fields'.");
        }

        if (catalog.Data is null || data?.TryGetValue(catalog.Data, out var rows) != true)
        {
            refuse("catalog.data", $"must be one of 'data': {string.Join(", ", data?.Keys.ToArray() ?? [])}.");
            return;
        }

        var reader = new RestFieldReader(catalog, data!, refuse);
        reader.CheckMeanings();
        reader.Check();
        new RestPeriodReader(catalog, data!, refuse).Check();

        // Without columns nothing below can be checked, and that was refused with the data.
        if (rows?.Columns is { Count: > 0 } columns)
        {
            CheckAgainst(columns, catalog, fields, refuse);
            CheckTable(columns, catalog.Table, fields, refuse);
            new RestCountingReader(catalog, columns, refuse).Check();
        }
    }

    public static RestCatalog Build(CatalogContent catalog, OrderedDictionary<string, DataContent?> data) =>
        RestPeriodReader.WithPeriod(RestCountingReader.WithCounting(Rows(catalog, data), catalog), catalog, data);

    private static RestCatalog Rows(CatalogContent catalog, OrderedDictionary<string, DataContent?> data) => new(
        catalog.Data!,
        catalog.Noun!.Trim(),
        catalog.Item!.Trim(),
        catalog.Items!.Trim(),
        catalog.System!.Trim(),
        ListNote(catalog),
        Template(catalog.Name),
        Template(catalog.Identify),
        [.. catalog.Order!.OfType<string>()],
        catalog.Missing!.Trim(),
        [.. catalog.Line!.Select(part => Part(part!))],
        new RestLimits(catalog.Limits!.Rows!.Value, catalog.Limits.ChartCategories!.Value, catalog.Limits.TokensPerRow!.Value),
        Trimmed(catalog.AsksForAll),
        catalog.ItemField,
        new RestFieldBuilder(catalog, data).Build())
    {
        Subject = (catalog.Subject ?? catalog.Item!).Trim(),
        Table = [.. TableOf(catalog, data[catalog.Data!]!.Columns!)],
    };

    /// <summary>The columns the file names, or else every column of the data by its own name.</summary>
    private static IEnumerable<RestTableColumn> TableOf(CatalogContent catalog, OrderedDictionary<string, ColumnContent?> columns) =>
        (catalog.Table ?? columns.Select(column => KeyValuePair.Create(column.Key, (string?)column.Key))).Select(shown =>
        {
            var (title, value) = (shown.Key.Trim(), shown.Value!);
            if (columns.TryGetValue(value, out var column))
            {
                return new RestTableColumn(new TableColumn(title, KindOf(column!.Type!)), value, IsField: false);
            }

            var field = catalog.Fields![value]!;
            var kind = field.Kind == RestFieldReader.TimeOfDay ? TableColumnKind.Time : RestFieldReader.IsNumber(field) ? TableColumnKind.Number : TableColumnKind.Text;
            return new RestTableColumn(new TableColumn(title, kind) { Unit = kind == TableColumnKind.Number ? field.Unit?.Trim() : null }, value, IsField: true);
        });

    private static TableColumnKind KindOf(string type) => type switch
    {
        RestDataReader.NumberType => TableColumnKind.Number,
        RestDataReader.DateType => TableColumnKind.Date,
        RestDataReader.TimeType => TableColumnKind.Time,
        RestDataReader.MonthType => TableColumnKind.Moment,
        _ => TableColumnKind.Text,
    };

    private static RestLinePart Part(LinePartContent part)
    {
        var built = new RestLinePart(Template(part.Text), part.Else is null ? null : Template(part.Else)) { When = [.. (part.When ?? []).OfType<string>()] };
        return part.Separator is { } separator ? built with { Separator = separator } : built;
    }

    /// <summary>The note with the limits it names, so each is written in one place: "sent after {terlambat.limit}".</summary>
    private static string? ListNote(CatalogContent catalog) =>
        catalog.ListNote is null ? null : Template(catalog.ListNote).Write(name => catalog.Fields![name[..^LimitName.Length]]!.Limit!);

    private static IEnumerable<string> LimitNames(CatalogContent catalog) =>
        (catalog.Fields ?? []).Where(field => field.Value?.Kind == RestFieldReader.After).Select(field => field.Key + LimitName);

    private static void CheckWords(CatalogContent catalog, Action<string, string> refuse)
    {
        Require("catalog.noun", catalog.Noun, "the word counted in the data's lines, in the users' language.", refuse);
        Require("catalog.item", catalog.Item, "one row, in English, such as \"item\".", refuse);
        Require("catalog.items", catalog.Items, "several rows, in English, such as \"items\".", refuse);
        Require("catalog.system", catalog.System, "where the data is from, in English, such as \"the warehouse system\".", refuse);
        Require("catalog.missing", catalog.Missing, "what is written for a value a row does not have.", refuse);
        if (catalog.ListNote is not null)
        {
            CheckTemplate("catalog.listNote", catalog.ListNote, "what is said once before a list. Leave it out to say nothing", [.. LimitNames(catalog)], refuse);
        }

        if (catalog.Subject is not null && string.IsNullOrWhiteSpace(catalog.Subject))
        {
            refuse("catalog.subject", "must not be empty. Leave it out when 'item' says what the rows are about.");
        }

        CheckList("catalog.asksForAll", catalog.AsksForAll, refuse);
        var used = (catalog.Fields?.Values.ToArray() ?? []).SelectMany(field => (field?.IgnoresAny ?? []).Concat(field?.IgnoresOnly ?? [])).ToHashSet();
        foreach (var (name, words) in catalog.WordLists ?? [])
        {
            if (words is not { Count: > 0 })
            {
                refuse($"catalog.wordLists.{name}", "must hold at least one word.");
            }

            CheckList($"catalog.wordLists.{name}", words, refuse);
            if (!used.Contains(name))
            {
                refuse($"catalog.wordLists.{name}", "is not used by any field.");
            }
        }
    }

    private static void CheckLimits(LimitsContent? limits, Action<string, string> refuse)
    {
        if (limits?.Rows is null or < 1 or > MaxRows)
        {
            refuse("catalog.limits.rows", $"must be 1 to {MaxRows}: how many rows the model gets at most.");
        }

        if (limits?.ChartCategories is null or < 1 or > MaxRows)
        {
            refuse("catalog.limits.chartCategories", $"must be 1 to {MaxRows}: how many bars a chart has at most.");
        }

        if (limits?.TokensPerRow is null or < 1 or > MaxTokensPerRow)
        {
            refuse("catalog.limits.tokensPerRow", $"must be 1 to {MaxTokensPerRow}: about how many tokens one row takes.");
        }
    }

    private static void CheckTable(
        OrderedDictionary<string, ColumnContent?> columns, OrderedDictionary<string, string?>? table, OrderedDictionary<string, FieldContent?> fields, Action<string, string> refuse)
    {
        ConnectorFileChecks.CheckTable("catalog.table", table, refuse);
        string[] values = [.. columns.Keys.Union(fields.Where(field => field.Value?.From is null && (RestFieldReader.IsNumber(field.Value) || RestFieldReader.IsYesOrNo(field.Value))).Select(field => field.Key))];
        foreach (var (title, value) in (table ?? []).Where(shown => !string.IsNullOrWhiteSpace(shown.Value) && !values.Contains(shown.Value)))
        {
            refuse("catalog.table", $"has '{title}' with '{value}', which a row does not have. There is: {string.Join(", ", values)}.");
        }
    }

    /// <summary>What names a column, checked against the columns the data has.</summary>
    private static void CheckAgainst(
        OrderedDictionary<string, ColumnContent?> columns, CatalogContent catalog, OrderedDictionary<string, FieldContent?> fields, Action<string, string> refuse)
    {
        if (catalog.Order is not { Count: > 0 })
        {
            refuse("catalog.order", "must name at least one column the rows are ordered by.");
        }

        foreach (var column in (catalog.Order ?? []).Where(column => column is null || !columns.ContainsKey(column)))
        {
            refuse("catalog.order", $"names '{column}', which is not a column of 'data.{catalog.Data}'.");
        }

        // A row is written from its columns and from what is worked out from them.
        string[] values = [.. columns.Keys.Union(fields.Where(field => field.Value?.From is null && RestFieldReader.IsWorkedOut(field.Value)).Select(field => field.Key))];
        CheckTemplate("catalog.name", catalog.Name, "a row's name, such as \"{nama}\"", [.. columns.Keys], refuse);
        CheckTemplate("catalog.identify", catalog.Identify, "a row in a count line, such as \"{nama}, kode {kode}\"", [.. columns.Keys], refuse);
        if (catalog.Line is not { Count: > 0 })
        {
            refuse("catalog.line", "must have at least one part: a row with every detail.");
        }

        foreach (var part in catalog.Line ?? [])
        {
            CheckTemplate("catalog.line", part?.Text, "a part's 'text'", values, refuse);
            if (part?.Else is not null)
            {
                CheckTemplate("catalog.line", part.Else, "a part's 'else'", values, refuse);
            }
        }
    }
}
