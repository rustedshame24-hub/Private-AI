using System.Collections.Concurrent;
using System.Text.Json;
using PrivateAI.Application.Connectors;

namespace PrivateAI.TestSupport;

/// <summary>
/// Stands in for a remote system behind a connector: offers the tools a test defines, answers every call with the
/// same result, and records the typed arguments it received. Hands out itself as the only connection.
/// </summary>
public sealed class ScriptedToolServer : IRemoteToolServer, IRemoteToolServerFactory
{
    private readonly ConcurrentQueue<(string Name, IReadOnlyDictionary<string, object?> Arguments)> _calls = new();

    public ScriptedToolServer(IReadOnlyList<RemoteTool> tools, RemoteToolResult result)
    {
        Tools = tools;
        Result = result;
    }

    public IReadOnlyList<RemoteTool> Tools { get; }

    public RemoteToolResult Result { get; }

    /// <summary>When set, every request fails with it, as a system that is down would.</summary>
    public RemoteToolServerError? Failure { get; init; }

    public IReadOnlyList<(string Name, IReadOnlyDictionary<string, object?> Arguments)> Calls => [.. _calls];

    /// <summary>A tool whose arguments are described by <paramref name="properties"/> (JSON schema properties).</summary>
    public static RemoteTool Tool(string name, string description, string properties, params string[] required) =>
        new(
            name,
            description,
            JsonSerializer.SerializeToElement(new
            {
                type = "object",
                properties = JsonSerializer.Deserialize<JsonElement>(properties),
                required,
            }),
            OutputSchema: null);

    public IRemoteToolServer Create(ConnectorDefinition definition) => this;

    public Task<IReadOnlyList<RemoteTool>> ListToolsAsync(CancellationToken cancellationToken) =>
        Failure is { } failure ? Task.FromException<IReadOnlyList<RemoteTool>>(Failed(failure)) : Task.FromResult(Tools);

    public Task<RemoteToolResult> CallAsync(string name, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        if (Failure is { } failure)
        {
            return Task.FromException<RemoteToolResult>(Failed(failure));
        }

        _calls.Enqueue((name, arguments));
        return Task.FromResult(Result);
    }

    // The registry disposes a connection it replaces; this one is shared by the whole test, so it stays usable.
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static RemoteToolServerException Failed(RemoteToolServerError error) => new(error, $"Scripted failure: {error}.");
}
