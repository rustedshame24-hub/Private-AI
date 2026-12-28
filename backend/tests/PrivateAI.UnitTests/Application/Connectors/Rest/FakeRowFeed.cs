using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>A system with a REST API in memory: gives fixed rows, remembers what it was asked, and can be told to fail.</summary>
internal sealed class FakeRowFeed(params IReadOnlyList<RestRow> rows) : IRestRowFeed
{
    /// <summary>What a failure says to the administrator; the model must never read it.</summary>
    public const string Reason = "http://gudang.internal refused the connection";

    private RemoteToolServerError _error;
    private int? _httpStatus;
    private int _failuresLeft;

    /// <summary>The path of every list asked for.</summary>
    public List<string> Asked { get; } = [];

    public void Fail(RemoteToolServerError error, int times = int.MaxValue, int? httpStatus = null) =>
        (_error, _failuresLeft, _httpStatus) = (error, times, httpStatus);

    public void Recover() => _failuresLeft = 0;

    public Task<FetchedRows> FetchAllAsync(
        RestConnectorDefinition definition, RestData data, (DateOnly First, DateOnly Last)? period, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Asked.Add(data.Path);
        return _failuresLeft-- > 0
            ? Task.FromException<FetchedRows>(new RemoteToolServerException(_error, Reason) { HttpStatus = _httpStatus })
            : Task.FromResult(new FetchedRows(rows, PageCount: 1));
    }
}
