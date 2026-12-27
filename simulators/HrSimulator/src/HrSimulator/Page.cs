using System.Globalization;

namespace HrSimulator;

/// <summary>
/// The part of a list a caller asks for with page (the first is 1) and pageSize. Without either, the whole list is sent.
/// </summary>
internal sealed record Page(int Number, int Size)
{
    private const int DefaultSize = 100;
    private const int MaxSize = 500;

    private static readonly Page WholeList = new(1, int.MaxValue);

    /// <summary>Reads the query string; a problem is added to <paramref name="errors"/> under its parameter.</summary>
    public static Page Parse(string? page, string? pageSize, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(page) && string.IsNullOrWhiteSpace(pageSize))
        {
            return WholeList;
        }

        // A size that is too large is refused, not lowered: a caller may take a page with fewer rows than it asked for as the last one.
        return new Page(
            ParseNumber(nameof(page), page, 1, int.MaxValue, errors),
            ParseNumber(nameof(pageSize), pageSize, DefaultSize, MaxSize, errors));
    }

    public IReadOnlyList<T> Of<T>(IEnumerable<T> items) =>
        [.. items.Skip((int)Math.Min((Number - 1L) * Size, int.MaxValue)).Take(Size)];

    private static int ParseNumber(string name, string? value, int without, int max, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return without;
        }

        if (int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= max)
        {
            return number;
        }

        errors[name] = [$"{name} must be a whole number from 1 to {max}."];
        return without;
    }
}
