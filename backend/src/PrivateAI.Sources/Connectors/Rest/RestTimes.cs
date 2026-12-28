using System.Globalization;
using System.Text.RegularExpressions;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Times of day as whole minutes since midnight, so they can be compared and averaged like any number.</summary>
internal static partial class RestTimes
{
    /// <summary>What a filter on a time must be, said when it cannot be read.</summary>
    public const string Expected = "a time or a comparison such as >08:00, <07:30 or 07:00-08:00";

    private const string TimeFormat = "HH:mm";

    public static string Written(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>The time a number of minutes is, "07:58".</summary>
    public static string Written(double minutes) =>
        Written(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Round(minutes, MidpointRounding.AwayFromZero))));

    public static int? Minutes(TimeOnly? time) => time is { } at ? (int)at.ToTimeSpan().TotalMinutes : null;

    /// <summary>"&gt;08:10" as "&gt;490": every time of day (or hour alone) as whole minutes since midnight.</summary>
    public static string InMinutes(string text) =>
        ClockTime().Replace(text, match => (int.Parse(match.Groups["h"].Value, CultureInfo.InvariantCulture) * 60
            + (match.Groups["m"].Success ? int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture) : 0)).ToString(CultureInfo.InvariantCulture));

    [GeneratedRegex(@"(?<!\d)(?<h>[01]?\d|2[0-3])(?:[:.](?<m>[0-5]\d))?(?!\d)")]
    private static partial Regex ClockTime();
}
