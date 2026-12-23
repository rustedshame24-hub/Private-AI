using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;

namespace MaintenanceSimulator.Tests;

/// <summary>An MCP client connected to the simulator in memory with the tests' token.</summary>
internal static class McpTestClient
{
    public static Task<McpClient> ConnectAsync(WebApplicationFactory<Program> simulator, CancellationToken cancellationToken)
    {
        var http = simulator.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", SimulatorFactory.Token);
        var transport = new HttpClientTransport(
            new() { Endpoint = new Uri(http.BaseAddress!, "/mcp"), Name = "simulator tests" },
            http,
            NullLoggerFactory.Instance,
            ownsHttpClient: true);
        return McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
    }
}
