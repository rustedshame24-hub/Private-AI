using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Querying;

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

        spec = AlongTime(catalog.Adjust(spec));
        if (spec.ChartNotes.Count > 0)
        {
            context.Run.Decided(ToolDecisionCode.ChartAdjusted, spec.GroupBy.Count > 0 ? spec.GroupBy[0].Name : null);
        }

        var notes = new List<string>(spec.Notes);
        var filters = new List<FieldFilter<T>>();
        foreach (var asked in spec.Filters)
        {
            var filter = Read(catalog, asked, items, context, notes);
            if (filter.Error is not null)
            {
                context.Run.Decided(ToolDecisionCode.UnreadableValue, asked.Field.Name);
                return new QueryResult<T> { Spec = spec, Error = filter.Error };
            }

            if (filter.Notes.Count > 0)
            {
                context.Run.Decided(ToolDecisionCode.UnknownValue, asked.Field.Name);
            }

            filters.Add(filter);
            notes.AddRange(filter.Notes);
        }

        // Read over every item, so a category's values are those in the data, not only in the matches.
        FieldFilter<T>? condition = null;
        if (spec.Measure.Condition is { } counted)
        {
            condition = counted.Field.Filter(counted.Value, items, context);
            if (condition.Error is not null)
            {
                return new QueryResult<T> { Spec = spec, Error = condition.Error };
            }
        }

        var matches = Order(catalog, spec, items.Where(item => filters.TrueForAll(filter => filter.Matches(item))), filters, context);
        var result = new QueryResult<T>
        {
            Spec = spec,
            // Once each: two arguments can come down to the same filter (kota and dept both "Gudang").
            Filters = [.. filters.Select(filter => filter.Description).Distinct(StringComparer.Ordinal)],
            Notes = notes,
            Annotations = [.. filters.Select(filter => filter.Annotate).OfType<Func<T, string?>>()],
            Matches = matches,
            Total = catalog.Weigh(matches),
            Rows = spec.GroupBy.Count == 0 ? Limited(spec, matches, context) : matches,
        };

        return spec.GroupBy.Count == 0
            ? result with { Overall = spec.Measure.IsCount ? null : Measured(catalog, spec.Measure, condition, matches, context) }
            : result with { Groups = Grouped(catalog, spec, condition, matches, context) };
    }

    /// <summary>A line goes along time: of two fields along the one that is about it, and always in its order.</summary>
    private static QuerySpec<T> AlongTime<T>(QuerySpec<T> spec) =>
        spec.Chart == ChartKind.Line && spec.GroupBy.FirstOrDefault(field => field.IsOverTime) is { } time
            ? spec with { GroupBy = [time, .. spec.GroupBy.Where(field => field != time)], Sort = null }
            : spec;

    /// <summary>
    /// The filter for one argument. A value the model put in the wrong field is read where it finds someone, and the
    /// model is told: free text that finds nobody but is a value of a category ("Gudang" given as the name), and a
    /// category value that does not exist but is one of another category (kota = "Gudang", measured with llama3.1:8b,
    /// 4 of 6: "kalau Gudang saja?" after a question about a city) or is in free text (kota = "Perum Griya Asri",
    /// measured with qwen3:8b, 2 of 2: it is an address).
    /// </summary>
    private static FieldFilter<T> Read<T>(FieldCatalog<T> catalog, FilterText<T> asked, IReadOnlyList<T> items, QueryContext context, List<string> notes)
    {
        var filter = asked.Field.Filter(asked.Text, items, context);
        var matchesSome = items.Any(filter.Matches);
        if (filter.Error is not null || (matchesSome && !filter.FoundNothingAsked))
        {
            return filter;
        }

        var categories = catalog.Fields.OfType<CategoryField<T>>().Where(field => field != asked.Field);
        IEnumerable<Field<T>> elsewhere = asked.Field switch
        {
            TextField<T> => categories,
            // "bukan Gudang" as the city matches every item; in free text it would do so too, whatever the value is.
            CategoryField<T> when matchesSome => categories,
            CategoryField<T> when filter.FoundNothingAsked =>
                [.. categories, .. catalog.Fields.OfType<TextField<T>>().OrderBy(field => field == catalog.ItemField)],
            _ => [],
        };
        foreach (var field in elsewhere)
        {
            var instead = field.Filter(asked.Text, items, context);
            if (!instead.FoundNothingAsked && instead.Notes.Count == 0 && items.Any(instead.Matches))
            {
                context.Run.Decided(ToolDecisionCode.ReadAsOtherField, asked.Field.Name, field.Name);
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
        if (spec.Sort is { Field: { } field } sort)
        {
            // Items without a value come last, whichever way the rest is sorted.
            return [.. sort.HighFirst
                ? byDefault.OrderBy(item => field.SortKey(item, context) is null).ThenByDescending(item => field.SortKey(item, context))
                : byDefault.OrderBy(item => field.SortKey(item, context) is null).ThenBy(item => field.SortKey(item, context))];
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

        if (spec.Sort is not { Field: { } field })
        {
            return matches[..limit];
        }

        var last = field.SortKey(matches[limit - 1], context);
        return [.. matches.Take(limit).Concat(matches.Skip(limit).TakeWhile(item => Equals(field.SortKey(item, context), last)))];
    }

    private static GroupTable<T> Grouped<T>(
        FieldCatalog<T> catalog, QuerySpec<T> spec, FieldFilter<T>? condition, List<T> matches, QueryContext context)
    {
        var first = spec.GroupBy[0].Group(matches, context);
        var second = spec.GroupBy.Count > 1 ? spec.GroupBy[1].Group(matches, context) : null;
        var percents = Percents.Of([.. first.Groups.Select(group => catalog.Weigh(group.Members)), catalog.Weigh(first.NotRecorded)]);
        var rows = first.Groups.Select((group, index) => new GroupRow<T>(
                group.Label,
                group.Members,
                percents[index],
                second is null ? [] : [.. second.Groups.Select(column => (IReadOnlyList<T>)[.. group.Members.Intersect(column.Members)])],
                spec.Measure.IsCount ? null : Measured(catalog, spec.Measure, condition, group.Members, context))
            {
                Count = catalog.Weigh(group.Members),
            })
            .ToList();
        // Each group's share of what met the condition in all groups: the slices of a pie of late days or days present.
        var partTotal = 0;
        if (spec.Measure.Kind == MeasureKind.CountWhere)
        {
            var parts = Percents.Of([.. rows.Select(row => row.Value!.Part)]);
            partTotal = rows.Sum(row => row.Value!.Part);
            rows = [.. rows.Select((row, index) => row with { Value = row.Value! with { PartPercent = parts[index] } })];
        }

        var groupCount = rows.Count;
        if (spec.Sort is { Field: null } byValue)
        {
            rows = ByValue(spec, rows, byValue.HighFirst);
        }

        return new GroupTable<T>(
            spec.GroupBy[0],
            rows,
            first.NotRecorded,
            percents[^1],
            spec.GroupBy.Count > 1 ? spec.GroupBy[1] : null,
            second is null ? [] : [.. second.Groups.Select(column => column.Label)],
            second?.NotRecorded ?? [])
        {
            SortedHighFirst = spec.Sort is { Field: null } sorted ? sorted.HighFirst : null,
            GroupCount = groupCount,
            PartTotal = partTotal,
        };
    }

    /// <summary>
    /// The groups ordered by their count or measure (groups without a value last), and the first
    /// <see cref="QuerySpec{T}.Limit"/> with every group tied with the last of them.
    /// </summary>
    private static List<GroupRow<T>> ByValue<T>(QuerySpec<T> spec, List<GroupRow<T>> rows, bool highFirst)
    {
        double? Key(GroupRow<T> row) => spec.Measure.IsCount ? row.Count : row.Value?.Value;

        var ordered = (highFirst
            ? rows.OrderBy(row => Key(row) is null).ThenByDescending(Key)
            : rows.OrderBy(row => Key(row) is null).ThenBy(Key)).ToList();
        if (spec.Limit is not { } limit || limit >= ordered.Count)
        {
            return ordered;
        }

        var last = Key(ordered[limit - 1]);
        return [.. ordered.Take(limit).Concat(ordered.Skip(limit).TakeWhile(row => Key(row) == last))];
    }

    /// <summary>
    /// What <paramref name="measure"/> works out over <paramref name="items"/>: how many meet a condition or their share,
    /// or the average, largest or smallest value of a number field and who has it, over the items that have a value.
    /// </summary>
    private static MeasureValue<T>? Measured<T>(
        FieldCatalog<T> catalog, Measure<T> measure, FieldFilter<T>? condition, IReadOnlyList<T> items, QueryContext context)
    {
        var total = catalog.Weigh(items);
        switch (measure.Kind)
        {
            case MeasureKind.CountWhere or MeasureKind.Percent:
                var met = items.Where(condition!.Matches).ToList();
                var part = catalog.Weigh(met);
                if (measure.Kind == MeasureKind.CountWhere)
                {
                    return new MeasureValue<T>(part, met, total) { Part = part };
                }

                return total == 0 ? null : new MeasureValue<T>(Math.Round(100.0 * part / total, MidpointRounding.AwayFromZero), met, total) { Part = part };

            case MeasureKind.Distinct:
                var distinct = catalog.Distinct!;
                List<T> different = [.. items.GroupBy(distinct.Key, StringComparer.Ordinal).Select(group => group.First())];
                return new MeasureValue<T>(different.Count, different, total) { Part = different.Count };
        }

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

    /// <summary>What the matches count: their number, or their weights added up (<see cref="FieldCatalog{T}.Weight"/>).</summary>
    public int Total { get; init; }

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
    IReadOnlyList<T> ColumnsNotRecorded)
{
    /// <summary>True when the groups are sorted from the largest count or value, false from the smallest, null when not sorted by it.</summary>
    public bool? SortedHighFirst { get; init; }

    /// <summary>How many groups there were before only the first ones asked for were kept.</summary>
    public int GroupCount { get; init; }

    /// <summary>For a condition count, what met it in every group together (before only the first groups were kept).</summary>
    public int PartTotal { get; init; }
}

/// <summary>One group: its members, their share of all matches, and per value of the second field.</summary>
/// <param name="Split">The members per column of <see cref="GroupTable{T}.Columns"/>, in the same order.</param>
/// <param name="Value">The measure over the members; null for a count, or when none has a value.</param>
internal sealed record GroupRow<T>(
    string Label, IReadOnlyList<T> Members, int Percent, IReadOnlyList<IReadOnlyList<T>> Split, MeasureValue<T>? Value)
{
    /// <summary>What the members count: their number, or their weights added up (<see cref="FieldCatalog{T}.Weight"/>).</summary>
    public int Count { get; init; } = Members.Count;
}

/// <summary>
/// An average (rounded to one decimal), or the largest or smallest value and the items that have it; or how many items
/// meet a condition, or their share in whole percents, and those items.
/// </summary>
/// <param name="Counted">How many items had a value; for a condition, how many items there were.</param>
internal sealed record MeasureValue<T>(double Value, IReadOnlyList<T> Holders, int Counted)
{
    /// <summary>For a condition, what the items meeting it count; for different ones, how many there are.</summary>
    public int Part { get; init; }

    /// <summary>For a condition count per group, this group's share of <see cref="GroupTable{T}.PartTotal"/>, in whole percents.</summary>
    public int PartPercent { get; init; }
}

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
