using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace MaintenanceSimulator.Tests;

/// <summary>The MCP door, called the way a vendor's customer would: over HTTP, with a token.</summary>
public sealed class McpToolsTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seven_read_only_tools_are_offered_each_with_a_description_and_a_result_schema()
    {
        await using var client = await ConnectAsync();

        var tools = await client.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(
            ["downtime_summary", "get_work_order", "list_assets", "list_maintenance_schedule", "list_spare_parts", "list_work_orders", "work_order_summary"],
            tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));
        Assert.All(tools, tool => Assert.False(string.IsNullOrWhiteSpace(tool.Description)));
        Assert.All(tools, tool => Assert.True(tool.ProtocolTool.OutputSchema is { ValueKind: JsonValueKind.Object }));
        Assert.All(tools, tool => Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint));
    }

    [Fact]
    public async Task The_parameters_keep_the_vendors_names()
    {
        await using var client = await ConnectAsync();

        var tools = await client.ListToolsAsync(cancellationToken: Ct);

        var spareParts = tools.Single(tool => tool.Name == "list_spare_parts").ProtocolTool.InputSchema.GetProperty("properties");
        Assert.True(spareParts.TryGetProperty("below_minimum", out _));
        var summary = tools.Single(tool => tool.Name == "downtime_summary").ProtocolTool.InputSchema;
        Assert.Equal(["group_by"], summary.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    [Fact]
    public async Task A_tool_answers_as_text_and_as_structured_rows()
    {
        await using var client = await ConnectAsync();

        var result = await client.CallToolAsync(
            "downtime_summary",
            new Dictionary<string, object?> { ["group_by"] = "asset", ["from"] = "2026-12-01", ["to"] = "2026-12-31" },
            cancellationToken: Ct);

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("191", Assert.IsType<TextContentBlock>(result.Content[0]).Text, StringComparison.Ordinal);
        var rows = JsonSerializer.SerializeToElement(result.StructuredContent).GetProperty("rows");
        Assert.Equal(3, rows.GetArrayLength());
        Assert.Equal("M-06", rows[2].GetProperty("group").GetString());
        Assert.Equal(191, rows[2].GetProperty("downtime_minutes").GetInt32());
    }

    [Fact]
    public async Task An_unknown_value_is_a_tool_error_that_names_the_valid_ones()
    {
        await using var client = await ConnectAsync();

        var result = await client.CallToolAsync(
            "list_work_orders", new Dictionary<string, object?> { ["status"] = "libur" }, cancellationToken: Ct);

        Assert.True(result.IsError);
        Assert.Contains("waiting_parts", Assert.IsType<TextContentBlock>(result.Content[0]).Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("list_work_orders", "status", "open", "/api/work-orders?status=open")]
    [InlineData("list_spare_parts", "below_minimum", true, "/api/spare-parts?below_minimum=true")]
    [InlineData("list_maintenance_schedule", "overdue", true, "/api/maintenance-schedule?overdue=true")]
    [InlineData("work_order_summary", "group_by", "month", "/api/work-orders/summary?group_by=month")]
    public async Task A_tool_and_its_rest_endpoint_return_the_same_rows(string tool, string argument, object value, string url)
    {
        await using var client = await ConnectAsync();
        using var http = factory.CreateClient();

        var result = await client.CallToolAsync(tool, new Dictionary<string, object?> { [argument] = value }, cancellationToken: Ct);
        var rest = await http.GetFromJsonAsync<JsonElement>(url, Ct);

        Assert.Equal(
            rest.GetProperty("rows").GetRawText(),
            JsonSerializer.SerializeToElement(result.StructuredContent).GetProperty("rows").GetRawText());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("a-wrong-token-0123456789abcdef0123456789")]
    public async Task Without_the_right_token_the_mcp_door_stays_closed(string? token)
    {
        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await http.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<McpClient> ConnectAsync()
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", SimulatorFactory.Token);
        var transport = new HttpClientTransport(
            new() { Endpoint = new Uri(http.BaseAddress!, "/mcp"), Name = "simulator tests" }, http, NullLoggerFactory.Instance, ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: Ct);
    }
}
