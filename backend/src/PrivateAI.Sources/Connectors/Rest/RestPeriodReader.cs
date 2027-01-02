using static PrivateAI.Sources.Connectors.Rest.RestFileText;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// Reads what a catalog says about data that is asked for by period: the arguments of the period, the list with details that is
/// joined, and the system's own counts for long periods.
/// </summary>
internal sealed class RestPeriodReader(CatalogContent catalog, OrderedDictionary<string, DataContent?> lists, Action<string, string> refuse)
{
    private const int MaxMonths = 120;
    private const int MinRollupMonths = 2;

    private OrderedDictionary<string, FieldContent?> Fields => catalog.Fields!;

    /// <summary>The lists the catalog is about, for the check that no list was written for nothing.</summary>
    public static IReadOnlyCollection<string> UsedLists(CatalogContent? catalog) =>
        catalog?.Data is null ? [] : [.. new[] { catalog.Data, catalog.Join?.Data, catalog.Rollup?.Data }.OfType<string>()];

    public void Check()
    {
        CheckPeriod();
        CheckJoin();
        if (catalog.Rollup is { } rollup)
        {
            CheckRollup(rollup);
        }
    }

    public static RestCatalog WithPeriod(RestCatalog built, CatalogContent catalog, OrderedDictionary<string, DataContent?> lists)
    {
        ArgumentNullException.ThrowIfNull(built);

        return built with
        {
            Period = catalog.Period is { } period
                ? new RestAskedPeriod(period.Field!, period.From!, period.To!, period.MaxMonths!.Value)
                : null,
            Join = catalog.Join is { } join ? new RestJoin(join.Data!, join.On!) : null,
            Rollup = catalog.Rollup is { } rollup
                ? new RestRollup(rollup.FromMonths!.Value, rollup.CountedFrom!.Trim(), rollup.OnlyCounts!.Trim(), Counts(built, rollup, lists))
                : null,
        };
    }

    /// <summary>
    /// The counts as a catalog of their own: the same fields, conditions and charts, as far as they are about what the counts
    /// are counted by.
    /// </summary>
    private static RestCatalog Counts(RestCatalog rows, RollupContent rollup, OrderedDictionary<string, DataContent?> lists)
    {
        var fields = rollup.Fields!
            .Select(counted => Reading(rows.Fields.Single(field => field.Name == counted.Key), counted.Value!, lists[rollup.Data!]!.Columns!))
            .ToList();
        var identify = Template(rollup.Identify);
        List<RestCondition> conditions = [.. rows.Conditions.Where(condition => rollup.Fields!.ContainsKey(condition.Field))];
        return rows with
        {
            Data = rollup.Data!,
            Item = rollup.Item!.Trim(),
            Items = rollup.Items!.Trim(),
            Weight = rollup.Weight,
            ListNote = null,
            Name = identify,
            Identify = identify,
            Order = [.. rollup.Order!.OfType<string>()],
            Table = [],
            Line = [new RestLinePart(identify, Else: null)],
            ItemField = null,
            Fields = fields,
            Conditions = conditions,
            Distinct = null,
            Charts = rows.Charts is { } charts ? Counted(charts) : null,
            GroupDetail = [.. rows.GroupDetail.Where(detail => IsCounted(detail.Condition)).Select(detail => new RestGroupDetail(detail.Condition, Lists: false, With: null))],
        };

        bool IsCounted(string condition) => conditions.Exists(counted => counted.Label == condition);

        RestCharts Counted(RestCharts charts)
        {
            var isSplit = charts.SplitBy is { } split && rollup.Fields!.ContainsKey(split);
            return charts with
            {
                SplitBy = isSplit ? charts.SplitBy : null,
                SplitNote = isSplit ? charts.SplitNote : null,
                NarrowedBy = [.. charts.NarrowedBy.Where(rollup.Fields!.ContainsKey)],
                PieShows = charts.PieShows is { } pie && rollup.Fields!.ContainsKey(pie.Per) && IsCounted(pie.Counts) ? pie : null,
            };
        }
    }

    private static RestField Reading(RestField field, string column, OrderedDictionary<string, ColumnContent?> columns) => field switch
    {
        RestCategoryField category => category with { Column = column, KnownValues = Trimmed(columns[column]!.OneOf) },
        _ => field with { Column = column },
    };

    private void CheckPeriod()
    {
        var fetched = lists.GetValueOrDefault(catalog.Data!)?.Period;
        if (catalog.Period is not { } period)
        {
            if (fetched is not null)
            {
                refuse("catalog.period", $"is required: 'data.{catalog.Data}' is asked for by period, so every question needs one.");
            }

            return;
        }

        if (fetched is null)
        {
            refuse("catalog.period", $"needs 'period' in 'data.{catalog.Data}': how the list is asked for by period.");
        }

        if (period.Field is null || Fields.GetValueOrDefault(period.Field) is not { Kind: RestFieldReader.Date, From: null } day || (fetched is not null && day.Column != fetched.Column))
        {
            refuse("catalog.period.field", $"must name the field of the kind '{RestFieldReader.Date}' that reads the column '{fetched?.Column}'.");
        }

        CheckArgument("catalog.period.from", period.From, "the first day");
        CheckArgument("catalog.period.to", period.To, "the last day");
        if (period.MaxMonths is null or < 1 or > MaxMonths)
        {
            refuse("catalog.period.maxMonths", $"must be 1 to {MaxMonths}: how many months one question may cover.");
        }
    }

    private void CheckArgument(string path, string? name, string what)
    {
        if (name is null || !RestFieldReader.ArgumentName().IsMatch(name))
        {
            refuse(path, $"must be the argument with {what}: a name of lowercase letters, digits and '_', starting with a letter.");
        }
    }

    private void CheckJoin()
    {
        if (catalog.Join is not { } join)
        {
            return;
        }

        if (join.Data is null || join.Data == catalog.Data || lists.GetValueOrDefault(join.Data) is not { Period: null } joined)
        {
            refuse("catalog.join.data", "must name another list of 'data', one that is fetched as a whole.");
        }
        else if (!IsText(joined, join.On) || !IsText(lists.GetValueOrDefault(catalog.Data!), join.On))
        {
            refuse("catalog.join.on", $"must name the '{RestDataReader.TextType}' column that both lists have.");
        }
    }

    private void CheckRollup(RollupContent rollup)
    {
        var longest = catalog.Period?.MaxMonths is >= MinRollupMonths and <= MaxMonths and var asked ? asked : MaxMonths;
        if (rollup.FromMonths is null or < MinRollupMonths || rollup.FromMonths > longest)
        {
            refuse("catalog.rollup.fromMonths", $"must be {MinRollupMonths} to {longest}: from how many months on the counts are used.");
        }

        Require("catalog.rollup.item", rollup.Item, "what is counted, in English, such as \"order\".", refuse);
        Require("catalog.rollup.items", rollup.Items, "several of them, in English, such as \"orders\".", refuse);
        Require("catalog.rollup.countedFrom", rollup.CountedFrom, "where the numbers are from, in English, such as \"orders per month and shelf\".", refuse);
        Require("catalog.rollup.onlyCounts", rollup.OnlyCounts, "what the counts have, with the fields as users know them, such as \"the orders per bulan and rak\".", refuse);
        if (rollup.Data is null || rollup.Data == catalog.Data || lists.GetValueOrDefault(rollup.Data) is not { Period: not null } counts)
        {
            refuse("catalog.rollup.data", "must name another list of 'data', one with 'period': it is asked for the same months.");
            return;
        }

        if (counts.Columns is not { Count: > 0 } columns)
        {
            return;
        }

        if (rollup.Weight is null || columns.GetValueOrDefault(rollup.Weight)?.Type != RestDataReader.NumberType || counts.Required?.Contains(rollup.Weight) != true)
        {
            refuse("catalog.rollup.weight", $"must name the '{RestDataReader.NumberType}' column with how many a row counts, one of 'required'.");
        }

        CheckTemplate("catalog.rollup.identify", rollup.Identify, "a row of the counts, such as \"{bulan} {rak}: {jumlah} pesanan\"", [.. columns.Keys], refuse);
        if (rollup.Order is not { Count: > 0 } || rollup.Order.Any(column => column is null || !columns.ContainsKey(column)))
        {
            refuse("catalog.rollup.order", $"must name the columns the counts are ordered by, from: {string.Join(", ", columns.Keys)}.");
        }

        if (rollup.Fields is not { Count: > 0 } fields)
        {
            refuse("catalog.rollup.fields", "must name the fields the counts are counted by, each with its column.");
            return;
        }

        foreach (var (name, column) in fields)
        {
            CheckCountedField($"catalog.rollup.fields.{name}", name, column, columns);
        }
    }

    private void CheckCountedField(string path, string name, string? column, OrderedDictionary<string, ColumnContent?> columns)
    {
        string[] types = Fields.GetValueOrDefault(name) switch
        {
            { Kind: RestFieldReader.Category } => [RestDataReader.TextType],
            { Kind: RestFieldReader.MonthOf } => [RestDataReader.MonthType, RestDataReader.DateType],
            _ => [],
        };
        if (types.Length == 0)
        {
            refuse(path, $"must be one of 'catalog.fields' of the kind '{RestFieldReader.Category}' or '{RestFieldReader.MonthOf}'.");
        }
        else if (column is null || !types.Contains(columns.GetValueOrDefault(column)?.Type))
        {
            refuse(path, $"must be a column of 'data.{catalog.Rollup!.Data}' of the type {string.Join(" or ", types.Select(type => $"'{type}'"))}.");
        }
    }

    private static bool IsText(DataContent? data, string? column) =>
        column is not null && data?.Columns?.GetValueOrDefault(column)?.Type == RestDataReader.TextType;
}
