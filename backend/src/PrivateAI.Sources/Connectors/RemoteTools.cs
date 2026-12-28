using System.Text.Json;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>A tool as a remote system defines it.</summary>
/// <param name="InputSchema">JSON schema of its arguments.</param>
/// <param name="OutputSchema">JSON schema of its structured result; <c>null</c> when it gives none.</param>
/// <param name="MarkedEffect">
/// What the vendor says it does to the data; <c>null</c> when the vendor says nothing. Not part of the fingerprint.
/// </param>
public sealed record RemoteTool(
    string Name, string Description, JsonElement InputSchema, JsonElement? OutputSchema, ToolEffect? MarkedEffect = null);

/// <summary>What a remote tool returned.</summary>
/// <param name="Text">The result as text, for the model.</param>
/// <param name="Structured">The result as data, when the system gives one; used for counting rows and for charts.</param>
/// <param name="IsError">The system refused the call; <paramref name="Text"/> says why.</param>
public sealed record RemoteToolResult(string Text, JsonElement? Structured, bool IsError);

/// <summary>Why a remote system could not be asked.</summary>
public enum RemoteToolServerError
{
    /// <summary>No connection: the system is down, or the address is wrong.</summary>
    Unreachable,

    /// <summary>The system refused the token.</summary>
    Unauthorized,

    /// <summary>The system did not answer within the connector's timeout.</summary>
    TimedOut,

    /// <summary>The system answered in a way that could not be used.</summary>
    Failed,
}

/// <summary>A remote system could not be asked. Its message is for the log and the administrator, never for the model.</summary>
public sealed class RemoteToolServerException(RemoteToolServerError error, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public RemoteToolServerError Error { get; } = error;

    /// <summary>What the system refused with, for the log; <c>null</c> when it did not answer.</summary>
    public int? HttpStatus { get; init; }
}

/// <summary>Calls the tools of a remote system.</summary>
public interface IRemoteToolCaller
{
    /// <summary>Calls one tool. A refusal by the system is a result with <see cref="RemoteToolResult.IsError"/>.</summary>
    /// <exception cref="RemoteToolServerException">The system could not be asked.</exception>
    Task<RemoteToolResult> CallAsync(string name, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken);
}

/// <summary>One connection to a remote system that offers tools, whatever protocol it speaks.</summary>
public interface IRemoteToolServer : IRemoteToolCaller, IAsyncDisposable
{
    /// <exception cref="RemoteToolServerException">The system could not be asked.</exception>
    Task<IReadOnlyList<RemoteTool>> ListToolsAsync(CancellationToken cancellationToken);
}

/// <summary>Opens a connection to the system a connector file describes.</summary>
public interface IRemoteToolServerFactory
{
    IRemoteToolServer Create(McpConnectorDefinition definition);
}
