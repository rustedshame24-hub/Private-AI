using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MockHrApi.Tests;

/// <summary>GET /api/employees of the dummy HR system: who works where (fictional people).</summary>
public sealed class EmployeeEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Lists_every_employee_with_their_department()
    {
        using var client = factory.CreateClient();

        var employees = await client.GetFromJsonAsync<JsonElement>("/api/employees", TestContext.Current.CancellationToken);

        (string?, string?, string?)[] expected =
        [
            ("K-001", "Budi Santoso", "Produksi"),
            ("K-002", "Siti Aminah", "Produksi"),
            ("K-003", "Andi Wijaya", "Quality Control"),
            ("K-004", "Dewi Kartika", "Quality Control"),
            ("K-005", "Agus Setiawan", "Gudang"),
            ("K-006", "Rina Marlina", "Gudang"),
        ];
        Assert.Equal(expected, employees.EnumerateArray().Select(employee => (
            employee.GetProperty("nik").GetString(),
            employee.GetProperty("nama").GetString(),
            employee.GetProperty("dept").GetString())));
    }
}
