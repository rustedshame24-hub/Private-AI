using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MaintenanceSimulator.Tests;

/// <summary>The read-only REST endpoints: the same data as the MCP tools, without a token, for a browser.</summary>
public sealed class RestEndpointTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/api/assets", 8)]
    [InlineData("/api/assets?line=Lini%20B", 3)]
    [InlineData("/api/work-orders?status=open", 3)]
    [InlineData("/api/work-orders/summary?group_by=status", 4)]
    [InlineData("/api/downtime/summary?group_by=asset&from=2026-12-01&to=2026-12-31", 3)]
    [InlineData("/api/maintenance-schedule?overdue=true", 4)]
    [InlineData("/api/spare-parts?below_minimum=true", 4)]
    public async Task An_endpoint_returns_its_rows_without_a_token(string url, int rows)
    {
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>(url, Ct);

        Assert.Equal(rows, body.GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task One_work_order_is_read_by_its_number_with_the_vendor_field_names()
    {
        using var client = factory.CreateClient();

        var order = await client.GetFromJsonAsync<JsonElement>("/api/work-orders/WO-2026-0136", Ct);

        Assert.Equal("M-02", order.GetProperty("asset").GetString());
        Assert.Equal(42, order.GetProperty("downtime_minutes").GetInt32());
        Assert.Equal("2026-12-12", order.GetProperty("opened").GetString());
    }

    [Fact]
    public async Task An_unknown_value_is_a_400_that_names_the_valid_ones()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/work-orders?status=libur", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("waiting_parts", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_work_order_that_does_not_exist_is_a_400_too()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/work-orders/WO-1", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
