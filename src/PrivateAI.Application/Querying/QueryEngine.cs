namespace PrivateAI.Application.Querying;

/// <summary>
/// Runs a <see cref="QuerySpec{T}"/> over a whole data set: filter, then either sort and limit (a list) or group and
/// measure (counts). Generic: it knows fields, never what the items are, so every combination of filters, order,
/// groups and measure goes through this one path.
/// </summary>
internal static class QueryEngine
{
    public static QueryResult<T> Run<T>(FieldCatalog<T> catalog, QuerySpec<T> spec, IReadOnlyList<T> items, QueryContext context)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(items);

        var notes = new List<string>(spec.Notes);
        var filters = new List<FieldFilter<T>>();
        foreach (var asked in spec.Filters)
        {
            var filter = Read(catalog, asked, items, context, notes);
            if (filter.Error is not null)
            {
                return new QueryResult<T> { Spec = spec, Error = filter.Error };
            }

            filters.Add(filter);
            notes.AddRange(filter.Notes);
        }

        var matches = Order(catalog, spec, items.Where(item => filters.TrueForAll(filter => filter.Matches(item))), filters, context);
        var result = new QueryResult<T>
        {
            Spec = spec,
            Filters = [.. filters.Select(filter => filter.Description)],
            Notes = notes,
            Annotations = [.. filters.Select(filter => filter.Annotate).OfType<Func<T, string?>>()],
            Matches = matches,
            Rows = Limited(spec, matches, context),
        };

        return spec.GroupBy.Count == 0
            ? result with { Overall = spec.Measure.IsCount ? null : Measured(spec.Measure, matches, context) }
            : result with { Groups = Grouped(spec, matches, context) };
    }

    /// <summary>
    /// The filter for one argument. A value the model put in the wrong field is read where it finds someone, and the
    /// model is told: free text that finds nobody but is a value of a category ("Gudang" given as the employee), and a
    /// category value that does not exist but is in free text (kota = "Perum Griya Asri", measured with qwen3:8b,
    /// 2 of 2: it is an address).
    /// </summary>
    private static FieldFilter<T> Read<T>(FieldCatalog<T> catalog, FilterText<T> asked, IReadOnlyList<T> items, QueryContext context, List<string> notes)
    {
        var filter = asked.Field.Filter(asked.Text, items, context);
        if (filter.Error is not null || items.Any(filter.Matches))
        {
            return filter;
        }

        IEnumerable<Field<T>> elsewhere = asked.Field switch
        {
            TextField<T> => catalog.Fields.OfType<CategoryField<T>>(),
            CategoryField<T> when filter.FoundNothingAsked => catalog.Fields.OfType<TextField<T>>().OrderBy(field => field == catalog.ItemField),
            _ => [],
        };
        foreach (var field in elsewhere)
        {
            var instead = field.Filter(asked.Text, items, context);
            if (!instead.FoundNothingAsked && instead.Notes.Count == 0 && items.Any(instead.Matches))
            {
                notes.Add($"'{asked.Text}' is in {field.Label}, so it was read as {field.Name}, not as {asked.Field.Name}.");
                return instead;
            }
        }

        return filter;
    }

    private static List<T> Order<T>(
        FieldCatalog<T> catalog, QuerySpec<T> spec, IEnumerable<T> matches, List<FieldFilter<T>> filters, QueryContext context)
    {
        var byDefault = matches.Order(catalog.DefaultOrder);
        if (spec.Sort is { } sort)
        {
            // Items without a value come last, whichever way the rest is sorted.
            return [.. sort.HighFirst
                ? byDefault.OrderBy(item => sort.Field.SortKey(item, context) is null).ThenByDescending(item => sort.Field.SortKey(item, context))
                : byDefault.OrderBy(item => sort.Field.SortKey(item, context) is null).ThenBy(item => sort.Field.SortKey(item, context))];
        }

        return filters.Select(filter => filter.Order).OfType<Func<T, IComparable?>>().FirstOrDefault() is { } order
            ? [.. byDefault.OrderBy(order)]
            : [.. byDefault];
    }

    /// <summary>The first <see cref="QuerySpec{T}.Limit"/> items, and every item tied with the last of them.</summary>
    private static List<T> Limited<T>(QuerySpec<T> spec, List<T> matches, QueryContext context)
    {
        if (spec.Limit is not { } limit || limit >= matches.Count)
        {
            return matches;
        }

        if (spec.Sort is not { } sort)
        {
            return matches[..limit];
        }

        var last = sort.Field.SortKey(matches[limit - 1], context);
        return [.. matches.Take(limit).Concat(matches.Skip(limit).TakeWhile(item => Equals(sort.Field.SortKey(item, context), last)))];
    }

    private static GroupTable<T> Grouped<T>(QuerySpec<T> spec, List<T> matches, QueryContext context)
    {
        var first = spec.GroupBy[0].Group(matches, context);
        var second = spec.GroupBy.Count > 1 ? spec.GroupBy[1].Group(matches, context) : null;
        var percents = Percents.Of([.. first.Groups.Select(group => group.Members.Count), first.NotRecorded.Count]);
        var rows = first.Groups.Select((group, index) => new GroupRow<T>(
                group.Label,
                group.Members,
                percents[index],
                second is null ? [] : [.. second.Groups.Select(column => (IReadOnlyList<T>)[.. group.Members.Intersect(column.Members)])],
                spec.Measure.IsCount ? null : Measured(spec.Measure, group.Members, context)))
            .ToList();
        return new GroupTable<T>(
            spec.GroupBy[0],
            rows,
            first.NotRecorded,
            percents[^1],
            spec.GroupBy.Count > 1 ? spec.GroupBy[1] : null,
            second is null ? [] : [.. second.Groups.Select(column => column.Label)],
            second?.NotRecorded ?? []);
    }

    /// <summary>The average, or the largest or smallest value and who has it, over the items that have a value.</summary>
    private static MeasureValue<T>? Measured<T>(Measure<T> measure, IReadOnlyList<T> items, QueryContext context)
    {
        var field = measure.Field!;
        var valued = items.Select(item => (Item: item, Value: field.ValueOf(item, context)))
            .Where(pair => pair.Value is not null)
            .Select(pair => (pair.Item, Value: pair.Value!.Value))
            .ToList();
        if (valued.Count == 0)
        {
            return null;
        }

        if (measure.Kind == MeasureKind.Average)
        {
            return new MeasureValue<T>(Math.Round(valued.Average(pair => pair.Value), 1, MidpointRounding.AwayFromZero), [], valued.Count);
        }

        var extreme = measure.Kind == MeasureKind.Highest ? valued.Max(pair => pair.Value) : valued.Min(pair => pair.Value);
        return new MeasureValue<T>(extreme, [.. valued.Where(pair => pair.Value == extreme).Select(pair => pair.Item)], valued.Count);
    }
}

/// <summary>What a query found, for the writer and the chart.</summary>
internal sealed record QueryResult<T>
{
    public required QuerySpec<T> Spec { get; init; }

    /// <summary>Why the query could not run; then nothing else is set.</summary>
    public string? Error { get; init; }

    /// <summary>What each filter looked for: "dept Gudang".</summary>
    public IReadOnlyList<string> Filters { get; init; } = [];

    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Details the filters add to each listed item.</summary>
    public IReadOnlyList<Func<T, string?>> Annotations { get; init; } = [];

    /// <summary>Every item that matches, in order.</summary>
    public IReadOnlyList<T> Matches { get; init; } = [];

    /// <summary>The matches to list: all, or the first asked for with ties.</summary>
    public IReadOnlyList<T> Rows { get; init; } = [];

    /// <summary>The measure over every match, when it is not a count and nothing is grouped.</summary>
    public MeasureValue<T>? Overall { get; init; }

    public GroupTable<T>? Groups { get; init; }
}

/// <summary>The matches per value of one field, optionally split per value of a second.</summary>
/// <param name="NotRecordedPercent">The share of the matches without a value for the first field.</param>
/// <param name="Columns">The second field's values, in order; empty with one field.</param>
/// <param name="ColumnsNotRecorded">Matches without a value for the second field.</param>
internal sealed record GroupTable<T>(
    Field<T> Field,
    IReadOnlyList<GroupRow<T>> Rows,
    IReadOnlyList<T> NotRecorded,
    int NotRecordedPercent,
    Field<T>? Second,
    IReadOnlyList<string> Columns,
    IReadOnlyList<T> ColumnsNotRecorded);

/// <summary>One group: its members, their share of all matches, and per value of the second field.</summary>
/// <param name="Split">The members per column of <see cref="GroupTable{T}.Columns"/>, in the same order.</param>
/// <param name="Value">The measure over the members; null for a count, or when none has a value.</param>
internal sealed record GroupRow<T>(
    string Label, IReadOnlyList<T> Members, int Percent, IReadOnlyList<IReadOnlyList<T>> Split, MeasureValue<T>? Value);

/// <summary>An average (rounded to one decimal), or the largest or smallest value and the items that have it.</summary>
/// <param name="Counted">How many items had a value.</param>
internal sealed record MeasureValue<T>(double Value, IReadOnlyList<T> Holders, int Counted);

/// <summary>Whole percentages that add up to 100.</summary>
internal static class Percents
{
    /// <summary>
    /// The share of each count in their total, rounded so that they add up to 100 (largest remainder): three groups
    /// of 2 are 34%, 33% and 33%, not 33% each, so the model never has to explain a missing percent.
    /// </summary>
    public static IReadOnlyList<int> Of(IReadOnlyList<int> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        var total = counts.Sum();
        if (total == 0)
        {
            return [.. counts.Select(_ => 0)];
        }

        var exact = counts.Select(count => count * 100.0 / total).ToList();
        var whole = exact.Select(share => (int)Math.Floor(share)).ToArray();
        var missing = 100 - whole.Sum();
        foreach (var index in exact.Select((share, index) => (Remainder: share - whole[index], Index: index))
                     .OrderByDescending(pair => pair.Remainder)
                     .ThenBy(pair => pair.Index)
                     .Take(missing)
                     .Select(pair => pair.Index))
        {
            whole[index]++;
        }

        return whole;
    }
}
