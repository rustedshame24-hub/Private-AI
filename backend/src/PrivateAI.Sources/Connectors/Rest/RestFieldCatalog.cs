using System.Globalization;
using System.Text;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Prompts;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// The fields and rows of a connector file for the query engine, which filters, sorts, counts and draws them as it does
/// any other data. Nothing here knows what the rows are.
/// </summary>
internal sealed class RestFieldCatalog : FieldCatalog<RestRow>
{
    // Longer lists of rows in a group's line are only counted.
    private const int MaxListed = 10;

    private const string DetailSeparator = "; ";

    private readonly RestCatalog _catalog;
    private readonly IReadOnlyList<(Field<RestRow> Field, IReadOnlyList<string> Words)> _superlatives;

    private readonly Dictionary<string, NumberField<RestRow>> _numbers;

    // The numbers a row's line can name; a time is written from its column.
    private readonly HashSet<string> _workedOut;

    // The columns with a few known values, which sort in the order the file lists them.
    private readonly Dictionary<string, IReadOnlyList<string>> _knownValues;

    private readonly HashSet<Field<RestRow>> _joined;
    private readonly HashSet<Field<RestRow>> _narrowing;
    private readonly IReadOnlyList<CategoryField<RestRow>> _complete;
    private readonly Field<RestRow>? _day;
    private readonly Field<RestRow>? _split;

    public RestFieldCatalog(RestCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        _catalog = catalog;
        Fields = [.. catalog.Fields.Select(field => RestFields.Build(field, catalog.Missing))];
        ItemField = Named(catalog.ItemField);
        AsksForAll = [.. catalog.AsksForAll.Select(QueryText.Words)];
        DefaultOrder = Comparer<RestRow>.Create(CompareByColumns);
        Conditions = [.. catalog.Conditions.Select(condition => new Condition<RestRow>(condition.Label, condition.Words, Named(condition.Field)!, condition.Value))];
        Distinct = catalog.Distinct is { } distinct
            ? new DistinctCount<RestRow>(distinct.Noun, row => row.Text(distinct.Column) ?? string.Empty, row => Written(distinct.Name, row), distinct.Words)
            : null;
        _numbers = Fields.OfType<NumberField<RestRow>>().ToDictionary(field => field.Name, StringComparer.Ordinal);
        _workedOut = [.. catalog.Fields.Where(field => field is RestYearsSinceField or RestYearOfField).Select(field => field.Name)];
        _superlatives =
        [
            .. catalog.Fields.Zip(Fields)
                .Where(pair => pair.First is RestYearsSinceField { Superlatives.Count: > 0 })
                .Select(pair => (pair.Second, ((RestYearsSinceField)pair.First).Superlatives)),
        ];
        var known = catalog.Fields.Zip(Fields).Where(pair => pair.First is RestCategoryField { KnownValues.Count: > 0 }).ToList();
        _complete = [.. known.Select(pair => (CategoryField<RestRow>)pair.Second)];
        _knownValues = known.Select(pair => (RestCategoryField)pair.First)
            .Where(field => field.From is null)
            .DistinctBy(field => field.Column)
            .ToDictionary(field => field.Column, field => field.KnownValues, StringComparer.Ordinal);
        _joined = [.. catalog.Fields.Zip(Fields).Where(pair => pair.First.From is not null).Select(pair => pair.Second)];
        _narrowing = [.. (catalog.Charts?.NarrowedBy ?? []).Select(name => Named(name)!)];
        _day = Named(catalog.Period?.Field);
        _split = Named(catalog.Charts?.SplitBy);
        Columns = [.. catalog.Table.Select(shown => new ItemColumn<RestRow>(shown.Column, shown.IsField ? WorkedOut(Named(shown.Value)!) : (row, _) => RestFields.Written(row, shown.Value)))];
    }

    public override IReadOnlyList<Field<RestRow>> Fields { get; }

    public override IReadOnlyList<ItemColumn<RestRow>> Columns { get; }

    public override IReadOnlyList<Condition<RestRow>> Conditions { get; }

    public override Field<RestRow>? ItemField { get; }

    public override IReadOnlyCollection<string> AsksForAll { get; }

    public override string Noun => _catalog.Noun;

    public override (string Singular, string Plural) Items => (_catalog.Item, _catalog.Items);

    public override string Source => _catalog.System;

    public override string ListNote => _catalog.ListNote is { } note ? $" {note}" : string.Empty;

    public override IComparer<RestRow> DefaultOrder { get; }

    public override DistinctCount<RestRow>? Distinct { get; }

    public override Field<RestRow>? DefaultChartGroup => _split;

    public override bool FoldsPieSlices => _catalog.Charts?.FoldsSmallSlices ?? false;

    /// <summary>Not where a row is about something that has more of them: each line names it already, and the sentence only takes room.</summary>
    public override bool NamesEveryMatch => Distinct is null && _catalog.Weight is null;

    public override int Weight(RestRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _catalog.Weight is { } weight ? item.Number(weight) ?? 0 : 1;
    }

    /// <summary>The rows of a period, as a filter on their day: "tanggal from 2026-12-01 to 2026-12-31".</summary>
    public FilterText<RestRow> PeriodFilter(DateOnly first, DateOnly last) => new(_day!, $"{RestFields.Written(first)} sampai {RestFields.Written(last)}");

    /// <summary>Whether the query filters, groups, sorts or works out by something of the joined list.</summary>
    public bool NeedsJoined(QuerySpec<RestRow> spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        return spec.Filters.Select(filter => filter.Field)
            .Concat(spec.GroupBy)
            .Concat(spec.GroupBy.Count > 0 ? _catalog.GroupDetail.Select(detail => ConditionOf(detail.Condition).Field) : [])
            .Append(spec.Sort?.Field)
            .Append(spec.Measure.Field)
            .Append(spec.Measure.Condition?.Field)
            .Any(field => field is not null && _joined.Contains(field));
    }

    public override string Name(RestRow item) => Written(_catalog.Name, item);

    public override string Identify(RestRow item) => Written(_catalog.Identify, item);

    public override string Line(RestRow item, QueryContext context)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);

        var line = new StringBuilder();
        foreach (var part in _catalog.Line.Where(part => part.When.Count == 0 || part.When.Any(Holds)))
        {
            var text = part.Else is { } instead && part.Text.Names.Any(name => ValueOf(name) is null) ? instead : part.Text;
            line.Append(line.Length > 0 ? part.Separator : string.Empty).Append(text.Write(name => ValueOf(name) ?? _catalog.Missing));
        }

        return line.ToString();

        bool Holds(string name) => _catalog.Conditions.Any(condition => condition.Label == name) ? Meets(name, [item], context)(item) : item.HasValue(name);

        string? ValueOf(string name) => _workedOut.Contains(name)
            ? _numbers[name].ValueOf(item, context)?.ToString(CultureInfo.InvariantCulture)
            : RestFields.Written(item, name);
    }

    /// <summary>The first field with a superlative in <paramref name="words"/>, in the file's order.</summary>
    public override Field<RestRow>? FieldOfSuperlative(string words)
    {
        var said = QueryText.Words(words);
        return _superlatives.FirstOrDefault(field => SortWords.HasAny(said, field.Words)).Field;
    }

    /// <summary>
    /// The query as this data answers it: the charts that say something about it, and per day of only some rows the different
    /// ones they are about ("berapa barang yang tertunda tiap hari").
    /// </summary>
    public override QuerySpec<RestRow> Adjust(QuerySpec<RestRow> spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        // "selesai, tertunda, batal" keeps every row, so it narrows nothing (measured with llama3.1:8b, 1 of 2: a pie chart was
        // then not drawn per status).
        spec = spec with { Filters = [.. spec.Filters.Where(filter => !_complete.Any(field => field == filter.Field && field.NamesEveryRanked(filter.Text)))] };

        // The counts of a system are no list of rows; without a split they are given per the field they are always split by.
        if (_catalog.Weight is not null && _split is not null && spec.GroupBy.Count == 0 && spec.Measure.IsCount)
        {
            spec = spec with { GroupBy = [_split] };
        }

        spec = AdjustChart(spec);
        return _catalog.Distinct is { PerDayWhenNarrowed: true } && spec.GroupBy is [var per] && per == _day && spec.Measure.IsCount && IsNarrowed(spec)
            ? spec with { Measure = new Measure<RestRow>(MeasureKind.Distinct, null) }
            : spec;
    }

    /// <summary>
    /// What the file says is written after a group's count: how many meet each condition, and which when there are few. Per the
    /// field the conditions are about, the members are named instead.
    /// </summary>
    public override string? GroupDetail(Field<RestRow> groupedBy, IReadOnlyList<RestRow> members, QueryContext context)
    {
        ArgumentNullException.ThrowIfNull(members);

        if (_catalog.GroupDetail.Count == 0 || groupedBy == _split)
        {
            return _catalog.Weight is null ? null : string.Empty;
        }

        return string.Join(DetailSeparator, _catalog.GroupDetail.Select(detail =>
        {
            var met = members.Where(Meets(detail.Condition, members, context)).ToList();
            var list = detail.Lists && met.Count is > 0 and <= MaxListed ? $" ({string.Join(", ", met.Select(row => Which(row) + With(detail, row)))})" : string.Empty;
            return string.Create(CultureInfo.InvariantCulture, $"{detail.Condition} {Weigh(met)}{list}");
        }));

        // What the group does not say yet: of one item the day, of one day the item.
        string Which(RestRow row) =>
            groupedBy == ItemField && _catalog.Period is { } period ? RestFields.Written(row, DayColumn(period))!
            : groupedBy == _day && Distinct is { } distinct ? distinct.Name(row)
            : Identify(row);

        string With(RestGroupDetail detail, RestRow row) =>
            detail.With is { } name && _numbers[name] is var field && field.ValueOf(row, context) is { } value ? $" {field.WithUnit(value)}" : string.Empty;
    }

    private QuerySpec<RestRow> AdjustChart(QuerySpec<RestRow> spec)
    {
        // A pie shows the parts of a whole, so a pie of a share is the pie of the rows, where that share is one slice (measured with
        // llama3.1:8b, 1 of 2: bars were drawn, and the answer said it could not show a pie).
        if (spec.Chart == ChartKind.Pie && spec.Measure.Kind == MeasureKind.Percent)
        {
            spec = spec with { Measure = new Measure<RestRow>(MeasureKind.Count, null) };
        }

        // A chart of only some rows is drawn as asked.
        if (_split is null || spec.Chart is not { } chart || spec.GroupBy is not [var per] || !spec.Measure.IsCount || per == _split || IsNarrowed(spec))
        {
            return spec;
        }

        if (chart != ChartKind.Pie)
        {
            return spec with { GroupBy = [per, _split] };
        }

        return _catalog.Charts!.PieShows is { } pie && per.Name == pie.Per
            ? spec with { Measure = new Measure<RestRow>(MeasureKind.CountWhere, null, ConditionOf(pie.Counts)), ChartNotes = [.. spec.ChartNotes, pie.Note] }
            : spec with { GroupBy = [_split], ChartNotes = [.. spec.ChartNotes, _catalog.Charts.SplitNote!] };
    }

    /// <summary>What a field says about a row, as a cell of a table.</summary>
    private static Func<RestRow, QueryContext, string?> WorkedOut(Field<RestRow> field) => field switch
    {
        NumberField<RestRow> number => (row, context) => number.ValueOf(row, context) is not { } value ? null
            : number.IsTimeOfDay ? number.WithUnit(value)
            : value.ToString(CultureInfo.InvariantCulture),
        FlagField<RestRow> flag => (row, context) => flag.ValueOf(row, context) is { } yes ? yes ? "Ya" : "Tidak" : null,
        _ => throw new InvalidOperationException($"A table has no column for the field '{field.Name}'."),
    };

    private bool IsNarrowed(QuerySpec<RestRow> spec) => spec.Filters.Any(filter => _narrowing.Contains(filter.Field));

    private Field<RestRow>? Named(string? name) => Fields.FirstOrDefault(field => field.Name == name);

    private Condition<RestRow> ConditionOf(string label) => Conditions.Single(condition => condition.Label == label);

    /// <param name="rows">The rows whose values there are.</param>
    private Func<RestRow, bool> Meets(string label, IReadOnlyList<RestRow> rows, QueryContext context)
    {
        var condition = ConditionOf(label);
        return condition.Field.Filter(condition.Value, rows, context).Matches;
    }

    private string DayColumn(RestAskedPeriod period) => _catalog.Fields.Single(field => field.Name == period.Field).Column;

    private string Written(TextTemplate template, RestRow row) => template.Write(column => RestFields.Written(row, column) ?? _catalog.Missing);

    private int CompareByColumns(RestRow left, RestRow right) =>
        _catalog.Order.Select(column => Compare(left, right, column)).FirstOrDefault(order => order != 0);

    private int Compare(RestRow left, RestRow right, string column)
    {
        var (first, second) = (RestFields.Written(left, column), RestFields.Written(right, column));
        if (first is null || second is null)
        {
            return (first is null).CompareTo(second is null); // a missing value comes last
        }

        if (_knownValues.TryGetValue(column, out var known))
        {
            return known.ToList().IndexOf(first).CompareTo(known.ToList().IndexOf(second));
        }

        return left.Number(column) is { } number ? number.CompareTo(right.Number(column)) : string.CompareOrdinal(first, second);
    }
}
