using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;

namespace MaintenanceSimulator.Tests;

/// <summary>
/// The contract between Private AI's MCP client and this simulator: the client is the one the API uses; only its
/// network is swapped for the simulator in memory.
/// </summary>
public sealed class McpConnectorContractTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_seven_tools_come_through_with_flat_parameters_and_a_result_schema()
    {
        await using var server = Server(SimulatorFactory.Token);

        var tools = await server.ListToolsAsync(Ct);

        Assert.Equal(7, tools.Count);
        Assert.All(tools, tool => Assert.Null(ToolParameters.Read(tool.InputSchema).Unsupported));
        Assert.All(tools, tool => Assert.NotNull(tool.OutputSchema));
        Assert.All(tools, tool => Assert.Equal(ToolEffect.ReadsData, tool.MarkedEffect));
        var downtime = ToolParameters.Read(tools.Single(tool => tool.Name == "downtime_summary").InputSchema).Parameters!;
        Assert.True(downtime.Single(parameter => parameter.Name == "group_by").Required);
        Assert.Equal(ConnectorParameterKind.TrueOrFalse, ToolParameters.Read(tools.Single(tool => tool.Name == "list_spare_parts").InputSchema)
            .Parameters!.Single(parameter => parameter.Name == "below_minimum").Kind);
    }

    [Fact]
    public async Task The_fingerprints_are_the_same_on_every_connection()
    {
        await using var first = Server(SimulatorFactory.Token);
        await using var second = Server(SimulatorFactory.Token);

        var before = (await first.ListToolsAsync(Ct)).Select(ToolDefinitionHash.Compute).Order(StringComparer.Ordinal);
        var after = (await second.ListToolsAsync(Ct)).Select(ToolDefinitionHash.Compute).Order(StringComparer.Ordinal);

        Assert.Equal(before, after);
    }

    [Fact]
    public async Task A_call_returns_text_and_rows()
    {
        await using var server = Server(SimulatorFactory.Token);

        var result = await server.CallAsync("list_spare_parts", new Dictionary<string, object?> { ["below_minimum"] = true }, Ct);

        Assert.False(result.IsError);
        Assert.Contains("SP-007", result.Text, StringComparison.Ordinal);
        Assert.Equal(4, result.Structured!.Value.GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task Typed_arguments_reach_the_tool_as_the_vendor_expects()
    {
        await using var server = Server(SimulatorFactory.Token);

        var result = await server.CallAsync(
            "downtime_summary",
            new Dictionary<string, object?> { ["group_by"] = "asset", ["from"] = "2026-12-01", ["to"] = "2026-12-31" },
            Ct);

        Assert.Equal(3, result.Structured!.Value.GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task A_refused_call_is_a_tool_error_with_the_vendors_message()
    {
        await using var server = Server(SimulatorFactory.Token);

        var result = await server.CallAsync("list_work_orders", new Dictionary<string, object?> { ["status"] = "libur" }, Ct);

        Assert.True(result.IsError);
        Assert.Contains("waiting_parts", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_result_is_not_an_error()
    {
        await using var server = Server(SimulatorFactory.Token);

        var result = await server.CallAsync("list_work_orders", new Dictionary<string, object?> { ["asset"] = "M-08" }, Ct);

        Assert.False(result.IsError);
        Assert.Equal(0, result.Structured!.Value.GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task A_wrong_token_is_reported_as_unauthorized()
    {
        await using var server = Server("a-wrong-token-0123456789abcdef0123456789");

        var error = await Assert.ThrowsAsync<RemoteToolServerException>(() => server.ListToolsAsync(Ct));

        Assert.Equal(RemoteToolServerError.Unauthorized, error.Error);
    }

    private McpToolServer Server(string token)
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new McpToolServer(http, new Uri(http.BaseAddress!, "/mcp"), "maintenance", TimeSpan.FromSeconds(10), NullLoggerFactory.Instance);
    }
}
