using Mediator;
using PrivateAI.SharedKernel.Tables;

namespace PrivateAI.Chat.Application.GetLatestTables;

/// <summary>
/// Which rows would what was looked up for this reply have now? The lookups run again as they ran then, and the model is not asked.
/// <c>null</c> when there is no such reply.
/// </summary>
public sealed record GetLatestTablesQuery(Guid ConversationId, Guid MessageId) : IQuery<LatestTables?>;

/// <param name="Tables">One for each tool call whose rows were not kept (<see cref="ShownToolCall.CanFetchRows"/>).</param>
public sealed record LatestTables(DateTimeOffset FetchedAt, IReadOnlyList<LatestTable> Tables);

/// <param name="ToolCall">Which tool call of the reply it is of, from 0.</param>
/// <param name="Table"><c>null</c> when there is a <paramref name="Problem"/>.</param>
/// <param name="DataAsOf">The day the data is from when the system could not be asked now; <c>null</c> when it is today's.</param>
public sealed record LatestTable(int ToolCall, DataTable? Table, LatestTableProblem? Problem = null, DateOnly? DataAsOf = null);

/// <summary>Why there is no table.</summary>
public enum LatestTableProblem
{
    /// <summary>The customer turned the source off, or took it away.</summary>
    SourceOff,

    /// <summary>The source is there, but does not have this tool any more.</summary>
    ToolGone,

    /// <summary>The system did not give the data.</summary>
    Unavailable,

    /// <summary>Nothing matches any more.</summary>
    NothingFound,
}
