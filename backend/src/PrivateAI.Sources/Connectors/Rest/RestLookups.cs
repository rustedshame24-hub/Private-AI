using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// What was looked up in a system with a REST API: "Pesanan rak A, 1–18 Des 2026: 42 pesanan". The arguments are read the way they
/// were when the tool ran, so the sentence says what was really asked.
/// </summary>
internal sealed class RestLookups : ILookupView
{
    private readonly RestConnectorDefinition _definition;
    private readonly RestFieldCatalog _catalog;
    private readonly Dictionary<string, int> _places;

    public RestLookups(RestConnectorDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        _definition = definition;
        _catalog = new RestFieldCatalog(definition.Catalog);
        _places = ConnectorLookups.Places(
            definition.Catalog.Fields.OfType<RestCategoryField>().Select(field => (IReadOnlyList<string>)[.. field.Ladder, .. field.KnownValues.Except(field.Ladder)]),
            ChartColors.Count);
    }

    public int? PlaceOf(string value) => _places.TryGetValue(value, out var place) ? place : null;

    public bool ListsRecords(string tool) => tool == _definition.Tools.List.Name;

    public LookupText? Describe(Lookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        var (list, count, help) = _definition.Tools;
        if (lookup.Tool == help.Name)
        {
            return null;
        }

        var isList = lookup.Tool == list.Name;
        if ((!isList && lookup.Tool != count.Name) || Read(lookup) is not { } asked)
        {
            return LookupText.AsCalled(lookup);
        }

        var (spec, period) = asked;
        var narrowed = spec.Filters.Select(Written).ToList();
        IEnumerable<string> parts = isList ? [Listed(list.Shown, narrowed)] : [QueryTitle.Of(_catalog, spec.Measure, spec.GroupBy), .. narrowed];
        if (spec.Sort is not null)
        {
            parts = parts.Append($"urut {lookup.Arguments.First(argument => QueryText.Words(argument.Key) == QuerySpecReader.SortArgument).Value.Trim()}");
        }

        if (spec.Limit is { } limit)
        {
            parts = parts.Append($"{limit} teratas");
        }

        if (period is { } days)
        {
            parts = parts.Append(LookupText.Period(days.First, days.Last));
        }

        // "Jumlah terlambat: 84 hari" would say that all 84 were late.
        var found = LookupText.Found(lookup, (isList ? list.Shown?.Counts : null) ?? _catalog.Noun, workedOutFrom: !isList && !spec.Measure.IsCount);
        return new LookupText($"{string.Join(", ", parts)}: {found}", period?.First, period?.Last);
    }

    /// <summary>What was asked, and for which days; <c>null</c> when the arguments cannot be read, as they were then refused.</summary>
    private (QuerySpec<RestRow> Spec, (DateOnly First, DateOnly Last)? Period)? Read(Lookup lookup)
    {
        var arguments = lookup.Arguments;
        (DateOnly First, DateOnly Last)? period = null;
        if (_definition.Catalog.Period is { } asked)
        {
            period = RestPeriodArguments.Read(asked, arguments, _catalog.AsksForAll, new QueryContext(lookup.AskedOn), out _);
            if (period is null)
            {
                return null;
            }

            arguments = arguments.Where(argument => argument.Key != asked.From && argument.Key != asked.To).ToDictionary();
        }

        return QuerySpecReader.TryRead(_catalog, arguments, out _) is { } spec ? (spec, period) : null;
    }

    private string Listed(ConnectorLookupTitle? shown, List<string> narrowed)
    {
        var title = shown?.Title ?? _definition.Source.Label;
        return narrowed.Count > 0 ? $"{title} {string.Join(", ", narrowed)}"
            : shown?.All ?? (_definition.Source.Words.Everything is { } everything ? $"{title} {everything}" : title);
    }

    /// <summary>A filter as the user would say it: "rak A", "tidak terlambat", and the thing itself by its name alone.</summary>
    private string Written(FilterText<RestRow> filter) =>
        filter.Field == _catalog.ItemField ? filter.Text
        : filter.Field is FlagField<RestRow> flag && flag.Asks(filter.Text) is { } yes ? yes ? flag.Label : $"tidak {flag.Label}"
        : ConnectorLookups.Labelled(filter.Field.Label, filter.Text);
}
