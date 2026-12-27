using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>A system with a REST API in memory: gives fixed rows, remembers what it was asked, and can be told to fail.</summary>
internal sealed class FakeRowFeed(params IReadOnlyList<RestRow> rows) : IRestRowFeed
{
    /// <summary>What a failure says to the administrator; the model must never read it.</summary>
    public const string Reason = "http://gudang.internal refused the connection";

    private RemoteToolServerError _error;
    private int _failuresLeft;

    /// <summary>The path of every list asked for.</summary>
    public List<string> Asked { get; } = [];

    public void Fail(RemoteToolServerError error, int times = int.MaxValue) => (_error, _failuresLeft) = (error, times);

    public void Recover() => _failuresLeft = 0;

    public Task<IReadOnlyList<RestRow>> FetchAllAsync(RestConnectorDefinition definition, RestData data, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Asked.Add(data.Path);
        return _failuresLeft-- > 0
            ? Task.FromException<IReadOnlyList<RestRow>>(new RemoteToolServerException(_error, Reason))
            : Task.FromResult(rows);
    }
}
