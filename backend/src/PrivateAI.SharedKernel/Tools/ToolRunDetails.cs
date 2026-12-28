namespace PrivateAI.SharedKernel.Tools;

/// <summary>What the code decided about a tool call that the model or the user may not expect.</summary>
public enum ToolDecisionCode
{
    /// <summary>A value was looked for in another field than the model put it in.</summary>
    ReadAsOtherField,

    /// <summary>A "bukan" that the question does not have was taken off the value.</summary>
    ExceptionDropped,

    /// <summary>The question asks to leave a value out, which the system cannot do.</summary>
    ExceptionRefused,

    /// <summary>The question names a value the model left out, so the code filled it in.</summary>
    FilledIn,

    /// <summary>The tool has no such argument; it was ignored.</summary>
    UnknownArgument,

    /// <summary>The argument's text could not be read.</summary>
    UnreadableValue,

    /// <summary>The value is not in the data, or in no list of the connector file.</summary>
    UnknownValue,

    /// <summary>More than one value fits the question.</summary>
    SeveralValues,

    /// <summary>The question names something the system does not keep.</summary>
    DataNotKept,

    /// <summary>The question needs a period and has none.</summary>
    PeriodMissing,

    /// <summary>The period is too long for what was asked.</summary>
    PeriodTooLong,

    /// <summary>The period goes past the last complete day.</summary>
    DataIncomplete,

    /// <summary>Answered from the system's own counts instead of its rows.</summary>
    SummaryUsed,

    /// <summary>The chart is per something else than was asked.</summary>
    ChartAdjusted,

    /// <summary>A chart was asked for, and none was drawn.</summary>
    ChartNotDrawn,

    /// <summary>There were no rows to answer from: the system could not be asked, or is left alone for a while.</summary>
    SystemUnavailable,
}

/// <summary>One decision, by its code and the names it is about. A value is never in it: values may be personal data.</summary>
/// <param name="Name">The argument or field; <c>null</c> when it is about the whole call.</param>
/// <param name="ReadAs">For <see cref="ToolDecisionCode.ReadAsOtherField"/>, the field it was read as.</param>
public sealed record ToolDecision(ToolDecisionCode Code, string? Name = null, string? ReadAs = null)
{
    /// <summary>As the log has it: "ReadAsOtherField:rak>barang".</summary>
    public override string ToString() =>
        $"{Code}{(Name is null ? string.Empty : $":{Name}")}{(ReadAs is null ? string.Empty : $">{ReadAs}")}";
}

/// <summary>How a tool came to its result, for the log: codes, names, numbers and dates, never a value.</summary>
public sealed record ToolRunDetails
{
    public static readonly ToolRunDetails None = new();

    public IReadOnlyList<ToolDecision> Decisions { get; init; } = [];

    /// <summary>How many rows the answer was worked out from; <c>null</c> when the system worked it out.</summary>
    public int? RowsRead { get; init; }

    /// <summary>The day of an earlier copy that was used because the system could not be asked; <c>null</c> when it is today's.</summary>
    public DateOnly? DataAsOf { get; init; }

    public DateOnly? PeriodFrom { get; init; }

    public DateOnly? PeriodTo { get; init; }
}
