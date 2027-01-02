namespace PrivateAI.Sources.Querying;

/// <summary>What was counted or worked out per what, as the user reads it: "Rata-rata umur per rak".</summary>
internal static class QueryTitle
{
    public static string Of<T>(FieldCatalog<T> catalog, Measure<T> measure, IReadOnlyList<Field<T>> groupBy)
    {
        ArgumentNullException.ThrowIfNull(groupBy);

        var counted = Of(catalog, measure);
        return groupBy.Count > 0 ? $"{counted} per {string.Join(" dan ", groupBy.Select(field => field.Label))}" : counted;
    }

    /// <summary>The same without what it is per: "Jumlah pesanan".</summary>
    public static string Of<T>(FieldCatalog<T> catalog, Measure<T> measure)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(measure);

        return measure.Kind switch
        {
            MeasureKind.Count => $"Jumlah {catalog.Noun}",
            MeasureKind.CountWhere => $"Jumlah {measure.Condition!.Label}",
            MeasureKind.Distinct => $"Jumlah {catalog.Distinct!.Noun}",
            MeasureKind.Percent => $"Persen {measure.Condition!.Label}",
            MeasureKind.Average => $"Rata-rata {measure.Field!.Label}",
            MeasureKind.Highest => $"{Capital(measure.Field!.Label)} tertinggi",
            _ => $"{Capital(measure.Field!.Label)} terendah",
        };
    }

    public static string Capital(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}
