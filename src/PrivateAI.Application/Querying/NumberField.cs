using System.Globalization;

namespace PrivateAI.Application.Querying;

/// <summary>
/// A whole number, often worked out from a date (umur, masa kerja, tahun masuk). A filter is a comparison as the user
/// wrote it (">30", "di atas 50", "30-40", "90-an"), read by <see cref="NumberRange"/>; counts are per group of
/// <paramref name="groupSize"/> values ("30–39 tahun"), every group from the first to the last, also those without
/// anyone, so a chart has no gaps.
/// </summary>
/// <param name="value">The item's value on the given day; null when it cannot be worked out (a date not recorded).</param>
/// <param name="unit">Written after a value, for example "tahun"; empty for a year.</param>
/// <param name="firstGroup">The first group, also when nobody is in it (masa kerja starts at 0); null for the smallest value's group.</param>
/// <param name="explain">How the value is worked out, said when counting per group: "whole years on 2026-12-20".</param>
/// <param name="largerIsOlder">True when a larger value means older or longer (umur, masa kerja), false for a year.</param>
internal sealed class NumberField<T>(
    string name,
    string label,
    IReadOnlyList<string> synonyms,
    Func<T, QueryContext, int?> value,
    string unit,
    int groupSize = 1,
    int? firstGroup = null,
    Func<QueryContext, string>? explain = null,
    bool largerIsOlder = false)
    : Field<T>(name, label, synonyms)
{
    public override bool CanGroup => true;

    public string Unit { get; } = unit;

    protected override bool LargerIsOlder => largerIsOlder;

    public int? ValueOf(T item, QueryContext context) => value(item, context);

    /// <summary>"umur 38 tahun", "tahun masuk 2018".</summary>
    public string Describe(int number) => string.Create(CultureInfo.InvariantCulture, $"{Label} {WithUnit(number)}");

    /// <summary>"38 tahun", "37,8 tahun" (a decimal comma, as Indonesian writes it), "2018".</summary>
    public string WithUnit(double number)
    {
        var written = number.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');
        return Unit.Length == 0 ? written : $"{written} {Unit}";
    }

    /// <summary>How the values are worked out, for the line before counts per group; null when that needs no saying.</summary>
    public string? Explain(QueryContext context) => explain?.Invoke(context);

    public override FieldFilter<T> Filter(string text, IReadOnlyList<T> items, QueryContext context)
    {
        if (QueryText.AsksForEmpty(text))
        {
            return new FieldFilter<T>(item => value(item, context) is null, $"{Label} not known");
        }

        if (NumberRange.Parse(text) is not { } range)
        {
            return FieldFilters.Invalid<T>(
                $"'{Name}' must be a whole number or a comparison such as >30, >=40, <5, 30-40 or \"di atas 50\" (got '{text}').");
        }

        return new FieldFilter<T>(item => value(item, context) is { } number && range.Contains(number), $"{Label} {range.Describe(Unit)}");
    }

    public override IComparable? SortKey(T item, QueryContext context) => value(item, context);

    public override string Direction(bool highFirst) => highFirst ? "highest first" : "lowest first";

    public override Buckets<T> Group(IReadOnlyList<T> items, QueryContext context)
    {
        var valued = items.Select(item => (Item: item, Value: value(item, context))).ToList();
        var notRecorded = valued.Where(pair => pair.Value is null).Select(pair => pair.Item).ToList();
        var known = valued.Where(pair => pair.Value is not null).Select(pair => (pair.Item, Start: GroupStart(pair.Value!.Value))).ToList();
        if (known.Count == 0)
        {
            return new Buckets<T>([], notRecorded);
        }

        var first = Math.Min(firstGroup ?? int.MaxValue, known.Min(pair => pair.Start));
        var last = known.Max(pair => pair.Start);
        var groups = new List<Bucket<T>>();
        for (var start = first; start <= last; start += groupSize)
        {
            groups.Add(new Bucket<T>(GroupLabel(start), [.. known.Where(pair => pair.Start == start).Select(pair => pair.Item)]));
        }

        return new Buckets<T>(groups, notRecorded);
    }

    private int GroupStart(int number) => (int)Math.Floor((double)(number - (firstGroup ?? 0)) / groupSize) * groupSize + (firstGroup ?? 0);

    private string GroupLabel(int start) =>
        groupSize == 1
            ? WithUnit(start)
            : string.Create(CultureInfo.InvariantCulture, $"{start}–{start + groupSize - 1}{(Unit.Length == 0 ? string.Empty : " " + Unit)}");
}
