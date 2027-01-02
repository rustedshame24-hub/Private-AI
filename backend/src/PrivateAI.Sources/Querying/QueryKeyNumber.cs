using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Querying;

/// <summary>The number of a result that is exactly one number.</summary>
internal static class QueryKeyNumber
{
    /// <summary>
    /// <c>null</c> when there are several, none, or when the answer is who or which has it ("tertua", "terlama"). One group counts
    /// when the user knows which it is: they asked for it, or it is the only moment in time.
    /// </summary>
    public static KeyNumber? Of<T>(FieldCatalog<T> catalog, QueryResult<T> result)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(result);

        if (result.Error is not null || result.Matches.Count == 0)
        {
            return null;
        }

        var measure = result.Spec.Measure;
        return result.Groups switch
        {
            null => Written(catalog, measure, result.Total, result.Overall),
            { Second: null, NotRecorded.Count: 0 } table when IsKnown(result.Spec, table.Field) && table.Rows.Where(row => row.Members.Count > 0).ToList() is [var only] =>
                Written(catalog, measure, only.Count, only.Value),
            _ => null,
        };
    }

    private static bool IsKnown<T>(QuerySpec<T> spec, Field<T> groupedBy) =>
        groupedBy.IsOverTime || spec.Filters.Any(filter => filter.Field == groupedBy);

    private static KeyNumber? Written<T>(FieldCatalog<T> catalog, Measure<T> measure, int count, MeasureValue<T>? value) => (measure.Kind, value) switch
    {
        (MeasureKind.Count, _) => KeyNumber.Of(count, catalog.Noun),
        (MeasureKind.CountWhere, { Part: var met }) => KeyNumber.Of(met, catalog.Noun),
        (MeasureKind.Distinct, { Part: var different }) => KeyNumber.Of(different, catalog.Distinct!.Noun),
        (MeasureKind.Percent, { Value: var share }) => new KeyNumber($"{KeyNumber.Of(share, null).Value}%", null),
        (MeasureKind.Average, { Value: var average }) => measure.Field!.IsTimeOfDay
            ? new KeyNumber(measure.Field.WithUnit(average), null)
            : KeyNumber.Of(average, measure.Field.Unit),
        _ => null,
    };
}
