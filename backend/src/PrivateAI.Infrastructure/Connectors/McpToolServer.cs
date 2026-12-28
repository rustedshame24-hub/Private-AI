using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Infrastructure.Connectors;

/// <summary>
/// A remote system reached over MCP (Streamable HTTP). Only tools are used: no sampling, resources or prompts.
/// The token travels in the <see cref="HttpClient"/>'s Authorization header and is never logged; neither are the
/// arguments of a call, only the tool's name.
/// </summary>
/// <remarks>
/// Public so the simulator's contract tests can use the very client the API uses. The connection is opened on the
/// first request and kept; every request has the connector's timeout.
/// </remarks>
public sealed partial class McpToolServer : IRemoteToolServer
{
    private const string ClientName = "Private AI";
    private const string ListToolsOperation = "tools/list";

    // Enough to end the session on a system that answers. HttpClient has no timeout of its own here, so without this a
    // system that hangs would hold up the next question, which waits for this connection to close.
    private static readonly TimeSpan GoodbyeTimeout = TimeSpan.FromSeconds(2);

    private readonly HttpClient _http;
    private readonly HttpClientTransport _transport;
    private readonly string _connectorId;
    private readonly TimeSpan _timeout;
    private readonly ILoggerFactory _loggers;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _connecting = new(1, 1);
    private McpClient? _client;

    /// <param name="http">Sends the requests and carries the token; disposed with this server.</param>
    public McpToolServer(HttpClient http, Uri endpoint, string connectorId, TimeSpan timeout, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);

        // Streamable HTTP only: the SDK's default would fall back to the older SSE transport when a request fails,
        // which hides the real error (a refused token, a system that is down) behind a second one.
        _transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = endpoint, Name = ClientName, TransportMode = HttpTransportMode.StreamableHttp },
            http,
            loggers,
            ownsHttpClient: true);
        _http = http;
        _connectorId = connectorId;
        _timeout = timeout;
        _loggers = loggers;
        _logger = loggers.CreateLogger<McpToolServer>();
    }

    public Task<IReadOnlyList<RemoteTool>> ListToolsAsync(CancellationToken cancellationToken) =>
        AskAsync(ListToolsOperation, async (client, limited) =>
        {
            var tools = await client.ListToolsAsync(cancellationToken: limited);
            return (IReadOnlyList<RemoteTool>)[.. tools.Select(tool => new RemoteTool(
                tool.Name, tool.Description ?? string.Empty, tool.ProtocolTool.InputSchema, tool.ProtocolTool.OutputSchema, EffectOf(tool.ProtocolTool.Annotations)))];
        }, cancellationToken);

    public Task<RemoteToolResult> CallAsync(string name, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken) =>
        AskAsync(name, async (client, limited) =>
        {
            var result = await client.CallToolAsync(name, arguments, cancellationToken: limited);
            var text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
            return new RemoteToolResult(text, result.StructuredContent, result.IsError == true);
        }, cancellationToken);

    /// <summary>What the vendor marked. A tool with contradicting marks counts as changing data, the careful reading.</summary>
    internal static ToolEffect? EffectOf(ToolAnnotations? marked) => marked switch
    {
        { ReadOnlyHint: false } or { DestructiveHint: true } => ToolEffect.ChangesData,
        { ReadOnlyHint: true } => ToolEffect.ReadsData,
        _ => null,
    };

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            try
            {
                await _client.DisposeAsync().AsTask().WaitAsync(GoodbyeTimeout);
            }
            catch (TimeoutException)
            {
                _http.Dispose(); // ends the request that is still waiting
            }
        }

        await _transport.DisposeAsync();
        _connecting.Dispose();
    }

    private async Task<T> AskAsync<T>(string operation, Func<McpClient, CancellationToken, Task<T>> ask, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_timeout);
        var started = Stopwatch.GetTimestamp();
        try
        {
            var client = await ConnectedAsync(limit.Token);
            var answer = await ask(client, limit.Token);
            LogAnswered(_logger, _connectorId, operation, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return answer;
        }
        catch (Exception exception) when (Translate(exception, timedOut: limit.IsCancellationRequested, cancellationToken) is { } failure)
        {
            LogFailed(_logger, _connectorId, operation, failure.Error, exception);
            throw failure;
        }
    }

    private async Task<McpClient> ConnectedAsync(CancellationToken cancellationToken)
    {
        if (_client is { } connected)
        {
            return connected;
        }

        await _connecting.WaitAsync(cancellationToken);
        try
        {
            return _client ??= await McpClient.CreateAsync(_transport, loggerFactory: _loggers, cancellationToken: cancellationToken);
        }
        finally
        {
            _connecting.Release();
        }
    }

    // The caller's own cancellation is not a failure of the remote system: it is passed on untouched.
    private static RemoteToolServerException? Translate(Exception exception, bool timedOut, CancellationToken cancellationToken) => exception switch
    {
        OperationCanceledException when cancellationToken.IsCancellationRequested => null,
        OperationCanceledException when timedOut =>
            new RemoteToolServerException(RemoteToolServerError.TimedOut, "The system did not answer in time.", exception),
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } refused =>
            new RemoteToolServerException(RemoteToolServerError.Unauthorized, "The system refused the token.", exception) { HttpStatus = (int?)refused.StatusCode },
        HttpRequestException failed =>
            new RemoteToolServerException(RemoteToolServerError.Unreachable, "The system could not be reached.", exception) { HttpStatus = (int?)failed.StatusCode },
        // Cancelled or disposed without a timeout: another request gave this connection up while this one was waiting.
        McpException or JsonException or IOException or OperationCanceledException or ObjectDisposedException =>
            new RemoteToolServerException(RemoteToolServerError.Failed, "The system answered in a way that could not be used.", exception),
        _ => null,
    };

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Connector {ConnectorId}: {Operation} answered in {ElapsedMs:F0} ms")]
    private static partial void LogAnswered(ILogger logger, string connectorId, string operation, double elapsedMs);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Connector {ConnectorId}: {Operation} failed ({Error})")]
    private static partial void LogFailed(ILogger logger, string connectorId, string operation, RemoteToolServerError error, Exception exception);
}
