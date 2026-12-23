using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HrSimulator.Tests;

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

    [Fact]
    public async Task Each_employee_has_their_education_city_birth_date_join_date_and_address()
    {
        using var client = factory.CreateClient();

        var siti = Assert.Single((await GetAsync(client, "/api/employees?nik=K-002")).EnumerateArray());

        Assert.Equal("D3", siti.GetProperty("pendidikan").GetString());
        Assert.Equal("D3 Teknik Kimia, Politeknik Negeri Bandung", siti.GetProperty("lulusan").GetString());
        Assert.Equal("Cikarang", siti.GetProperty("kota").GetString());
        Assert.Equal("1995-07-03", siti.GetProperty("tglLahir").GetString());
        Assert.Equal("2020-07-13", siti.GetProperty("tglMasuk").GetString());
        Assert.Equal("Jl. Melati Raya No. 8, Cikarang", siti.GetProperty("alamat").GetString());
    }

    [Theory]
    [InlineData("?nik=k-002", "K-002")]
    [InlineData("?nama=agus", "K-005")]
    [InlineData("?dept=gudang", "K-005,K-006")]
    [InlineData("?dept=Produksi&nama=siti", "K-002")]
    [InlineData("?dept=Keuangan", "")]
    [InlineData("?kota=bekasi", "K-001,K-003,K-006")]
    [InlineData("?pendidikan=d3", "K-002,K-006")]
    [InlineData("?kota=Bekasi&pendidikan=S1", "K-001,K-003")]
    public async Task Employees_are_filtered_like_attendance_ignoring_case(string query, string expected)
    {
        using var client = factory.CreateClient();

        var employees = await GetAsync(client, "/api/employees" + query);

        Assert.Equal(expected, string.Join(",", employees.EnumerateArray().Select(employee => employee.GetProperty("nik").GetString())));
    }

    [Fact]
    public async Task The_employee_number_links_an_employee_to_their_attendance()
    {
        using var client = factory.CreateClient();

        var employee = Assert.Single((await GetAsync(client, "/api/employees?nik=K-004")).EnumerateArray());
        var attendance = await GetAsync(client, "/api/attendance?nik=K-004&from=2026-12-01&to=2026-12-18");

        var records = attendance.GetProperty("records").EnumerateArray().ToList();
        Assert.NotEmpty(records);
        Assert.All(records, record =>
        {
            Assert.Equal(employee.GetProperty("nama").GetString(), record.GetProperty("nama").GetString());
            Assert.Equal(employee.GetProperty("dept").GetString(), record.GetProperty("dept").GetString());
        });
    }

    private static Task<JsonElement> GetAsync(HttpClient client, string path) =>
        client.GetFromJsonAsync<JsonElement>(path, TestContext.Current.CancellationToken);
}
