using System.Collections.Concurrent;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application;

/// <summary>Keeps every call to a customer's system that was logged; months are asked for at the same time.</summary>
internal sealed class RecordingConnectorCallLog : IConnectorCallLog
{
    private readonly ConcurrentQueue<ConnectorCall> _calls = new();

    public IReadOnlyList<ConnectorCall> Calls => [.. _calls];

    public void Write(ConnectorCall made) => _calls.Enqueue(made);
}
