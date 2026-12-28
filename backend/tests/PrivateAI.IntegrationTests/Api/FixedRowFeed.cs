using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>Stands in for the systems with a REST API: gives fixed rows, and counts how often it was asked.</summary>
internal sealed class FixedRowFeed(params IReadOnlyList<RestRow> rows) : IRestRowFeed
{
    private int _asked;

    public int Asked => _asked;

    public Task<FetchedRows> FetchAllAsync(
        RestConnectorDefinition definition, RestData data, (DateOnly First, DateOnly Last)? period, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _asked);
        return Task.FromResult(new FetchedRows(rows, PageCount: 1));
    }
}
