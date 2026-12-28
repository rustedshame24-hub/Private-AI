using System.Collections.Concurrent;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>Stands in for the systems with a REST API: gives fixed rows, or fails, and remembers what it was asked for.</summary>
/// <param name="rows">The rows of a list that is given as a whole.</param>
internal sealed class FixedRowFeed(params IReadOnlyList<RestRow> rows) : IRestRowFeed
{
    private readonly ConcurrentQueue<(DateOnly First, DateOnly Last)> _periods = [];
    private int _asked;

    public int Asked => _asked;

    /// <summary>The periods asked for, in the order asked.</summary>
    public IReadOnlyCollection<(DateOnly First, DateOnly Last)> Periods => _periods;

    /// <summary>The path of the list the rows are of; the other lists are then empty. <c>null</c> gives them for every list.</summary>
    public string? Path { get; init; }

    /// <summary>The rows of a list that is asked for per period.</summary>
    public IReadOnlyList<RestRow> Days { get; init; } = [];

    public Exception? Failure { get; init; }

    public Task<FetchedRows> FetchAllAsync(
        RestConnectorDefinition definition, RestData data, (DateOnly First, DateOnly Last)? period, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _asked);
        if (Failure is not null)
        {
            return Task.FromException<FetchedRows>(Failure);
        }

        if (period is not { } asked)
        {
            return Task.FromResult(new FetchedRows(Path is null || Path == data.Path ? rows : [], PageCount: 1));
        }

        _periods.Enqueue(asked);
        IReadOnlyList<RestRow> within = [.. Days.Where(row => row.Date(data.Period!.Column) is { } day && day >= asked.First && day <= asked.Last)];
        return Task.FromResult(new FetchedRows(within, PageCount: 1));
    }
}
