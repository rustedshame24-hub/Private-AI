namespace PrivateAI.SharedKernel.Charts;

/// <summary>
/// Which color of the palette each part of a chart is drawn in, from 1; <c>null</c> past the last one, for a color that is not
/// told apart. A color follows what it stands for and not where it is drawn: a status is the same in every chart.
/// </summary>
/// <param name="Categories">One per category: the slices of a pie, or the bars when there is one series.</param>
/// <param name="Series">One per series: the parts of the bars, or the lines.</param>
public sealed record ChartColors(IReadOnlyList<int?> Categories, IReadOnlyList<int?> Series)
{
    /// <summary>More colors cannot be told apart, also by people who do not see all of them.</summary>
    public const int Count = 6;

    /// <param name="placeOf">The place of a value that always has the same color; <c>null</c> for any other.</param>
    public static ChartColors Of(MessageChart chart, Func<string, int?> placeOf)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(placeOf);

        var series = Assigned([.. chart.Series.Select(one => one.Name)], placeOf);
        // Bars that all count one status are about that status, whatever they are per.
        return chart.Series is [var only] && Place(only.Name, placeOf) is { } color
            ? new ChartColors([.. chart.Categories.Select(_ => (int?)color)], series)
            : new ChartColors(Assigned(chart.Categories, placeOf), series);
    }

    /// <summary>The names with a place get it, and the others the colors that are left, in order.</summary>
    private static List<int?> Assigned(IReadOnlyList<string> names, Func<string, int?> placeOf)
    {
        var fixedPlaces = names.Select(name => Place(name, placeOf)).ToList();
        var left = new Queue<int>(Enumerable.Range(1, Count).Where(color => !fixedPlaces.Contains(color)));
        return [.. fixedPlaces.Select(place => place ?? (left.TryDequeue(out var color) ? color : (int?)null))];
    }

    private static int? Place(string name, Func<string, int?> placeOf) => placeOf(name) is { } place and >= 1 and <= Count ? place : null;
}
