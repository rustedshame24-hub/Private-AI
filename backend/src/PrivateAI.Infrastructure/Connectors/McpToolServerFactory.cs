using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PrivateAI.Application.Connectors;

namespace PrivateAI.Infrastructure.Connectors;

/// <summary>Opens an MCP connection to the system a connector file describes, with the token from the configuration.</summary>
public sealed class McpToolServerFactory(IHttpClientFactory clients, IConfiguration configuration, ILoggerFactory loggers)
    : IRemoteToolServerFactory
{
    /// <summary>The named <see cref="HttpClient"/> every connector uses.</summary>
    public const string HttpClientName = "connector";

    private const string BearerScheme = "Bearer";

    public IRemoteToolServer Create(ConnectorDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var http = clients.CreateClient(HttpClientName);
        // The connector's timeout applies per request, in McpToolServer; HttpClient's own would cut a long answer short.
        http.Timeout = Timeout.InfiniteTimeSpan;
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(BearerScheme, configuration[ConnectorFiles.TokenSetting(definition.Id)]);
        return new McpToolServer(http, definition.Url, definition.Id, definition.Timeout, loggers);
    }
}
