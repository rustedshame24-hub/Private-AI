using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>The two arguments of a period: what the model is told about them, and how they are read.</summary>
internal static class RestPeriodArguments
{
    // No sample values: a small model copies them into questions about everyone (measured).
    public static IReadOnlyList<ChatToolParameter> Parameters(RestAskedPeriod period) =>
    [
        new(period.From, "First day of the period, written as yyyy-MM-dd.", Required: true),
        new(period.To, $"Last day of the period, written as yyyy-MM-dd. For a single day use the same date as {period.From}.", Required: true),
    ];

    /// <summary>
    /// The period from the first argument to the second, each a date (yyyy-MM-dd) or a period in words ("bulan ini", "Desember
    /// 2026"): from the first day of the one to the last of the other. One alone is its period; dates in the wrong order are
    /// swapped.
    /// </summary>
    /// <param name="asksForAll">Words that fill an argument without giving a value.</param>
    public static (DateOnly First, DateOnly Last)? Read(
        RestAskedPeriod period, IReadOnlyDictionary<string, string> arguments, IReadOnlyCollection<string> asksForAll, QueryContext context, out string? error)
    {
        if (!TryReadOne(period.From, out var from, out error) || !TryReadOne(period.To, out var to, out error))
        {
            return null;
        }

        if (from is null && to is null)
        {
            context.Run.Decided(ToolDecisionCode.PeriodMissing);
            error = $"Give the period: '{period.From}' and '{period.To}' as yyyy-MM-dd (the same date for a single day). Ask the user for the period; do not guess.";
            return null;
        }

        var (first, last) = (from?.First ?? to!.Value.First, to?.Last ?? from!.Value.Last);
        return first <= last ? (first, last) : (last, first);

        // False with the reason when the argument names no period; not given is null.
        bool TryReadOne(string name, out (DateOnly First, DateOnly Last)? read, out string? problem)
        {
            (read, problem) = (null, null);
            if (!arguments.TryGetValue(name, out var text) || text.Trim() is not { Length: > 0 } given || QueryText.IsPlaceholder(given, asksForAll))
            {
                return true;
            }

            read = PeriodReader.Read(given, context.Today, past: true);
            if (read is null)
            {
                context.Run.Decided(ToolDecisionCode.UnreadableValue, name);
                problem = $"'{name}' must be a date written as yyyy-MM-dd, for example 2026-12-01 (got '{given}').";
            }

            return read is not null;
        }
    }
}
