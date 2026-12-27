using System.Globalization;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// The fields and rows of a connector file for the query engine, which filters, sorts, counts and draws them as it does
/// any other data. Nothing here knows what the rows are.
/// </summary>
internal sealed class RestFieldCatalog : FieldCatalog<RestRow>
{
    private const string PartSeparator = "; ";

    private readonly RestCatalog _catalog;
    private readonly IReadOnlyList<(Field<RestRow> Field, IReadOnlyList<string> Words)> _superlatives;

    // What is worked out from a column, by the name a row's line uses for it.
    private readonly Dictionary<string, NumberField<RestRow>> _workedOut;

    public RestFieldCatalog(RestCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        _catalog = catalog;
        Fields = [.. catalog.Fields.Select(RestFields.Build)];
        ItemField = Fields.FirstOrDefault(field => field.Name == catalog.ItemField);
        AsksForAll = [.. catalog.AsksForAll.Select(QueryText.Words)];
        DefaultOrder = Comparer<RestRow>.Create(CompareByColumns);
        _workedOut = Fields.OfType<NumberField<RestRow>>().ToDictionary(field => field.Name, StringComparer.Ordinal);
        _superlatives =
        [
            .. catalog.Fields.Zip(Fields)
                .Where(pair => pair.First is RestYearsSinceField { Superlatives.Count: > 0 })
                .Select(pair => (pair.Second, ((RestYearsSinceField)pair.First).Superlatives)),
        ];
    }

    public override IReadOnlyList<Field<RestRow>> Fields { get; }

    public override Field<RestRow>? ItemField { get; }

    public override IReadOnlyCollection<string> AsksForAll { get; }

    public override string Noun => _catalog.Noun;

    public override (string Singular, string Plural) Items => (_catalog.Item, _catalog.Items);

    public override string Source => _catalog.System;

    public override string ListNote => _catalog.ListNote is { } note ? $" {note}" : string.Empty;

    public override IComparer<RestRow> DefaultOrder { get; }

    public override string Name(RestRow item) => _catalog.Name.Write(column => Written(item, column) ?? _catalog.Missing);

    public override string Identify(RestRow item) => _catalog.Identify.Write(column => Written(item, column) ?? _catalog.Missing);

    public override string Line(RestRow item, QueryContext context)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);

        return string.Join(PartSeparator, _catalog.Line.Select(part =>
        {
            var text = part.Else is { } instead && part.Text.Names.Any(name => ValueOf(name) is null) ? instead : part.Text;
            return text.Write(name => ValueOf(name) ?? _catalog.Missing);
        }));

        string? ValueOf(string name) => _workedOut.TryGetValue(name, out var field)
            ? field.ValueOf(item, context)?.ToString(CultureInfo.InvariantCulture)
            : Written(item, name);
    }

    /// <summary>The first field with a superlative in <paramref name="words"/>, in the file's order.</summary>
    public override Field<RestRow>? FieldOfSuperlative(string words)
    {
        var said = QueryText.Words(words);
        return _superlatives.FirstOrDefault(field => SortWords.HasAny(said, field.Words)).Field;
    }

    /// <summary>A column's value as the model reads it; dates in a form that also sorts by day.</summary>
    private static string? Written(RestRow row, string column) => row.Text(column) ?? RestFields.Written(row.Date(column));

    private int CompareByColumns(RestRow left, RestRow right)
    {
        foreach (var column in _catalog.Order)
        {
            var (first, second) = (Written(left, column), Written(right, column));
            var order = first is null || second is null
                ? (first is null).CompareTo(second is null) // a missing value comes last
                : string.CompareOrdinal(first, second);
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }
}
