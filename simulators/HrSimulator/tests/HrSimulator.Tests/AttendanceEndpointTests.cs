using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HrSimulator.Tests;

/// <summary>
/// GET /api/attendance of the dummy HR system. The data is fictional: six employees over the fourteen working
/// days from 1 to 18 December 2026, with a few sick days, leave days, late arrivals and a forgotten clock-out.
/// </summary>
public sealed class AttendanceEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const int Employees = 6;
    private const int WorkingDays = 14;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_filters_every_record_is_returned_by_date_then_employee()
    {
        var body = await GetAsync("/api/attendance");

        var records = Records(body);
        Assert.Equal(Employees * WorkingDays, body.GetProperty("total").GetInt32());
        Assert.Equal(Employees * WorkingDays, records.Count);
        Assert.Equal(("2026-12-01", "K-001"), Key(records[0]));
        Assert.Equal(("2026-12-18", "K-006"), Key(records[^1]));
        Assert.Equal(records.OrderBy(Key).Select(Key), records.Select(Key));
    }

    [Fact]
    public async Task A_record_uses_the_hr_field_names_and_formats()
    {
        var record = Assert.Single(Records(await GetAsync("/api/attendance?nik=K-003&from=2026-12-01&to=2026-12-01")));

        Assert.Equal(
            ["nik", "nama", "dept", "tgl", "in", "out", "status"],
            record.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Andi Wijaya", record.GetProperty("nama").GetString());
        Assert.Equal("Quality Control", record.GetProperty("dept").GetString());
        Assert.Equal("2026-12-01", record.GetProperty("tgl").GetString());
        Assert.Matches("^0[78]:[0-5][0-9]$", record.GetProperty("in").GetString());
        Assert.Matches("^17:[0-5][0-9]$", record.GetProperty("out").GetString());
        Assert.Equal("Hadir", record.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Employee_number_selects_one_employee()
    {
        var records = Records(await GetAsync("/api/attendance?nik=k-002"));

        Assert.Equal(WorkingDays, records.Count);
        Assert.All(records, record => Assert.Equal("K-002", record.GetProperty("nik").GetString()));
    }

    [Fact]
    public async Task Part_of_a_name_finds_the_employee_whatever_the_case()
    {
        var records = Records(await GetAsync("/api/attendance?nama=siti"));

        Assert.Equal(WorkingDays, records.Count);
        Assert.All(records, record => Assert.Equal("Siti Aminah", record.GetProperty("nama").GetString()));
    }

    [Fact]
    public async Task Department_filter_ignores_case()
    {
        var records = Records(await GetAsync("/api/attendance?dept=gudang"));

        Assert.Equal(2 * WorkingDays, records.Count);
        Assert.All(records, record => Assert.Equal("Gudang", record.GetProperty("dept").GetString()));
    }

    [Fact]
    public async Task Date_range_includes_both_ends()
    {
        var records = Records(await GetAsync("/api/attendance?from=2026-12-03&to=2026-12-04"));

        Assert.Equal(2 * Employees, records.Count);
        Assert.Equal(["2026-12-03", "2026-12-04"], records.Select(record => record.GetProperty("tgl").GetString()).Distinct());
    }

    [Fact]
    public async Task Sick_days_have_no_clock_times()
    {
        var records = Records(await GetAsync("/api/attendance?status=sakit"));

        Assert.Equal([("2026-12-03", "K-002"), ("2026-12-04", "K-002")], records.Select(Key));
        Assert.All(records, record =>
        {
            Assert.Equal("Sakit", record.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, record.GetProperty("in").ValueKind);
            Assert.Equal(JsonValueKind.Null, record.GetProperty("out").ValueKind);
        });
    }

    [Fact]
    public async Task Leave_days_are_listed_with_status_cuti()
    {
        var records = Records(await GetAsync("/api/attendance?status=Cuti"));

        Assert.Equal([("2026-12-10", "K-004"), ("2026-12-11", "K-004"), ("2026-12-18", "K-006")], records.Select(Key));
    }

    [Fact]
    public async Task A_late_arrival_shows_in_the_clock_in_time()
    {
        var record = Assert.Single(Records(await GetAsync("/api/attendance?nik=K-001&from=2026-12-02&to=2026-12-02")));

        Assert.Equal("08:25", record.GetProperty("in").GetString());
        Assert.Equal("Hadir", record.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_forgotten_clock_out_is_null()
    {
        var record = Assert.Single(Records(await GetAsync("/api/attendance?nik=K-005&from=2026-12-07&to=2026-12-07")));

        Assert.Equal("Hadir", record.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, record.GetProperty("in").ValueKind);
        Assert.Equal(JsonValueKind.Null, record.GetProperty("out").ValueKind);
    }

    [Fact]
    public async Task Filters_combine()
    {
        var records = Records(await GetAsync("/api/attendance?dept=Produksi&status=Hadir&from=2026-12-03&to=2026-12-04"));

        // Siti (also Produksi) was sick on both days, so only Budi remains.
        Assert.Equal([("2026-12-03", "K-001"), ("2026-12-04", "K-001")], records.Select(Key));
    }

    [Fact]
    public async Task Unknown_employee_gives_an_empty_list()
    {
        var body = await GetAsync("/api/attendance?nik=K-999");

        Assert.Equal(0, body.GetProperty("total").GetInt32());
        Assert.Empty(Records(body));
    }

    [Theory]
    [InlineData("from=2026-13-01", "from")]
    [InlineData("to=kemarin", "to")]
    [InlineData("from=01/12/2026", "from")]
    [InlineData("status=Libur", "status")]
    [InlineData("from=2026-12-10&to=2026-12-01", "from")]
    public async Task Invalid_query_is_a_400_naming_the_parameter(string query, string parameter)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync($"/api/attendance?{query}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty(parameter, out _), problem.ToString());
    }

    private async Task<JsonElement> GetAsync(string path)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static List<JsonElement> Records(JsonElement body) => [.. body.GetProperty("records").EnumerateArray()];

    private static (string?, string?) Key(JsonElement record) =>
        (record.GetProperty("tgl").GetString(), record.GetProperty("nik").GetString());
}
