using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// Collects, while a tool call runs, what the log is told about it. One per call; every step adds what it decided, so a
/// call that ends early has its reasons too.
/// </summary>
internal sealed class RunNotes
{
    private readonly List<ToolDecision> _decisions = [];

    public int? RowsRead { get; set; }

    public DateOnly? DataAsOf { get; set; }

    public (DateOnly First, DateOnly Last)? Period { get; set; }

    /// <summary>Written down once, also when two steps read the same argument.</summary>
    /// <param name="name">An argument's or field's name, never its value.</param>
    public void Decided(ToolDecisionCode code, string? name = null, string? readAs = null)
    {
        var decision = new ToolDecision(code, name, readAs);
        if (!_decisions.Contains(decision))
        {
            _decisions.Add(decision);
        }
    }

    public ChatToolResult AddedTo(ChatToolResult result) => result with
    {
        Details = new ToolRunDetails
        {
            Decisions = [.. _decisions],
            RowsRead = RowsRead,
            DataAsOf = DataAsOf,
            PeriodFrom = Period?.First,
            PeriodTo = Period?.Last,
        },
    };
}
