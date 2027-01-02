namespace PrivateAI.Sources.Connectors;

/// <summary>
/// The values one argument of a remote tool takes, and what the users call them (ADR-0027). The lists are per argument, not
/// per system: the status of a machine and the status of a work order are different lists under the same argument name.
/// </summary>
/// <param name="Label">What the values are, in the user's words, such as "status pesanan".</param>
public sealed record ConnectorWordList(string Label, IReadOnlyList<KnownValue> Values)
{
    /// <summary>Whether it only turns a filter on, such as "terlambat"; there are no choices to offer then.</summary>
    public bool IsYesOrNo => Values.All(known => bool.TryParse(known.Value, out _));

    /// <summary>A value as users know it: a code as it is, and any other by what they call it, as "waiting" says nothing to them.</summary>
    public string NameOf(string value) =>
        Values.FirstOrDefault(known => string.Equals(known.Value, value, StringComparison.OrdinalIgnoreCase)) is { Words: [var word, ..] } && !value.Any(char.IsDigit)
            ? word
            : value;
}

/// <summary>A value as the remote system writes it.</summary>
/// <param name="Words">What users call it; its own name is always understood as well.</param>
public sealed record KnownValue(string Value, IReadOnlyList<string> Words);

/// <summary>The two date arguments of a remote tool that are one period to a user.</summary>
/// <param name="From">The argument that takes the first day.</param>
/// <param name="To">The argument that takes the last day.</param>
/// <param name="Month">Which one "Januari" is when nobody says the year.</param>
public sealed record ConnectorPeriod(string From, string To, MonthWithoutYear Month);

/// <summary>Which month a name without a year means.</summary>
public enum MonthWithoutYear
{
    /// <summary>The last one there was: for what has happened, such as orders.</summary>
    Last,

    /// <summary>The next one to come: for what is planned, such as deliveries.</summary>
    Next,
}
