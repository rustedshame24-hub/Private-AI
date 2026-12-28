namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// The dates a text for the model can name, worked out from today. Examples with real dates are copied far more reliably than
/// rules about dates are followed (measured with llama3.1:8b).
/// </summary>
internal static class RestDates
{
    /// <summary>The user's date, as in "Today is {today}".</summary>
    public const string Today = "today";

    private static readonly OrderedDictionary<string, Func<DateOnly, string>> Known = new(StringComparer.Ordinal)
    {
        [Today] = today => RestFields.Written(today),
        ["weekday"] = today => today.DayOfWeek.ToString(),
        ["year"] = today => RestFields.Written(today)[..4],
        ["yesterday"] = today => RestFields.Written(today.AddDays(-1)),
        ["lastWeek.first"] = today => RestFields.Written(Monday(today).AddDays(-7)),
        ["lastWeek.last"] = today => RestFields.Written(Monday(today).AddDays(-1)),
        ["thisMonth.first"] = today => RestFields.Written(FirstOfMonth(today)),
        ["thisMonth.day7"] = today => RestFields.Written(FirstOfMonth(today).AddDays(6)),
        ["thisMonth.last"] = today => RestFields.Written(FirstOfMonth(today).AddMonths(1).AddDays(-1)),
        ["lastMonth.first"] = today => RestFields.Written(FirstOfMonth(today).AddMonths(-1)),
        ["lastMonth.last"] = today => RestFields.Written(FirstOfMonth(today).AddDays(-1)),
    };

    public static IReadOnlyList<string> Names { get; } = [.. Known.Keys];

    public static string Write(string name, DateOnly today) => Known[name](today);

    private static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static DateOnly FirstOfMonth(DateOnly day) => new(day.Year, day.Month, 1);
}
