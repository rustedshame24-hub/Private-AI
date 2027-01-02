namespace PrivateAI.SharedKernel.Charts;

/// <summary>How a <see cref="MessageChart"/> is drawn.</summary>
public enum ChartKind
{
    /// <summary>Slices of one whole: a single series with one slice per category.</summary>
    Pie,

    /// <summary>One bar per category; with several series each bar is split into them (stacked).</summary>
    Bar,

    /// <summary>A line per series along categories that are points in time.</summary>
    Line,

    /// <summary>Several series as bars next to each other, a group of them per category.</summary>
    GroupedBar,
}

/// <summary>
/// A chart shown with a reply, for example orders per status. Its numbers are counted by code from a
/// tool's data, never written by the model, and it is stored with the tool call that produced it. It holds
/// counts only, no records.
/// </summary>
/// <param name="Title">What is counted, for example "Jumlah hari per status".</param>
/// <param name="Categories">The slices of a pie or the bars of a bar chart, in the order they are drawn.</param>
/// <param name="Series">The counts: one value per category in each series. A pie has exactly one series.</param>
public sealed record MessageChart(ChartKind Kind, string Title, IReadOnlyList<string> Categories, IReadOnlyList<ChartSeries> Series)
{
    public string Title { get; } = !string.IsNullOrWhiteSpace(Title)
        ? Title
        : throw new ArgumentException("A chart needs a title.", nameof(Title));

    public IReadOnlyList<string> Categories { get; } = ValidCategories(Categories);

    public IReadOnlyList<ChartSeries> Series { get; } = ValidSeries(Kind, Categories, Series);

    /// <summary>What the values count or measure, for example "menit" or "%"; <c>null</c> when that is not known.</summary>
    public string? Unit { get; init; }

    /// <summary>Whether the values are times of day, in minutes after midnight.</summary>
    public bool IsTimeOfDay { get; init; }

    /// <summary>Why it is not of the kind that was asked for, in the user's language; <c>null</c> when it is.</summary>
    public string? Note { get; init; }

    private static string[] ValidCategories(IReadOnlyList<string> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        if (categories.Count == 0 || categories.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A chart needs at least one category, and none may be blank.", nameof(categories));
        }

        return [.. categories];
    }

    private static ChartSeries[] ValidSeries(ChartKind kind, IReadOnlyList<string> categories, IReadOnlyList<ChartSeries> series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.Count == 0)
        {
            throw new ArgumentException("A chart needs at least one series.", nameof(series));
        }

        if (kind == ChartKind.Pie && series.Count != 1)
        {
            throw new ArgumentException("A pie chart has exactly one series.", nameof(series));
        }

        if (series.Any(one => one.Values.Count != categories.Count))
        {
            throw new ArgumentException("Every series needs exactly one value per category.", nameof(series));
        }

        return [.. series];
    }
}

/// <summary>One row of counts in a <see cref="MessageChart"/>.</summary>
/// <param name="Name">What is counted, for example "Hadir"; the legend of a stacked bar chart.</param>
/// <param name="Values">One count per category of the chart, in the same order; never negative.</param>
public sealed record ChartSeries(string Name, IReadOnlyList<int> Values)
{
    public string Name { get; } = !string.IsNullOrWhiteSpace(Name)
        ? Name
        : throw new ArgumentException("A series needs a name.", nameof(Name));

    public IReadOnlyList<int> Values { get; } = ValidValues(Values);

    private static int[] ValidValues(IReadOnlyList<int> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var value in values)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(values), value, "A count cannot be negative.");
            }
        }

        return [.. values];
    }
}
