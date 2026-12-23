using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HrSimulator.Tests;

/// <summary>
/// GET /api/attendance/summary of the dummy HR system: days per month, department and status, counted by the HR system,
/// for questions over long periods. Over the fictional December 2026: Gudang 27 Hadir and 1 Cuti (Rina, 18 Dec),
/// Produksi 26 Hadir and 2 Sakit (Siti, 3-4 Dec), Quality Control 26 Hadir and 2 Cuti (Dewi, 10-11 Dec).
/// </summary>
public sealed class AttendanceSummaryEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly (string Month, string Dept, string Status, int Days)[] December =
    [
        ("2026-12", "Gudang", "Hadir", 27),
        ("2026-12", "Gudang", "Cuti", 1),
        ("2026-12", "Produksi", "Hadir", 26),
        ("2026-12", "Produksi", "Sakit", 2),
        ("2026-12", "Quality Control", "Hadir", 26),
        ("2026-12", "Quality Control", "Cuti", 2),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Days_are_counted_per_month_department_and_status_in_that_order()
    {
        var body = await GetAsync("/api/attendance/summary?from=2026-12-01&to=2026-12-31");

        Assert.Equal(December, Rows(body));
    }

    [Fact]
    public async Task The_body_echoes_the_period_and_uses_the_hr_field_names()
    {
        var body = await GetAsync("/api/attendance/summary?from=2026-12-01&to=2026-12-31");

        Assert.Equal(["from", "to", "rows"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(("2026-12-01", "2026-12-31"), (body.GetProperty("from").GetString(), body.GetProperty("to").GetString()));
        Assert.Equal(["bulan", "dept", "status", "jumlahHari"], body.GetProperty("rows")[0].EnumerateObject().Select(property => property.Name));
    }

    [Fact]
    public async Task A_whole_year_counts_only_the_months_that_have_attendance()
    {
        Assert.Equal(December, Rows(await GetAsync("/api/attendance/summary?from=2026-01-01&to=2026-12-31")));
    }

    [Fact]
    public async Task Part_of_a_month_counts_only_its_days()
    {
        var rows = Rows(await GetAsync("/api/attendance/summary?from=2026-12-03&to=2026-12-04"));

        Assert.Equal([("2026-12", "Gudang", "Hadir", 4), ("2026-12", "Produksi", "Hadir", 2), ("2026-12", "Produksi", "Sakit", 2), ("2026-12", "Quality Control", "Hadir", 4)], rows);
    }

    [Fact]
    public async Task A_period_without_attendance_has_no_rows()
    {
        Assert.Empty(Rows(await GetAsync("/api/attendance/summary?from=2026-11-01&to=2026-11-30")));
    }

    /// <summary>
    /// The summary must be what counting the day-by-day records gives. The same check, against the real HR system,
    /// shows whether its summary can be trusted.
    /// </summary>
    [Theory]
    [InlineData("2026-12-01", "2026-12-31")]
    [InlineData("2026-12-03", "2026-12-11")]
    [InlineData("2026-12-18", "2026-12-18")]
    [InlineData("2026-01-01", "2026-12-31")]
    public async Task The_summary_equals_counting_the_day_by_day_records(string from, string to)
    {
        var records = (await GetAsync($"/api/attendance?from={from}&to={to}")).GetProperty("records").EnumerateArray()
            .Select(record => (
                Month: record.GetProperty("tgl").GetString()![..7],
                Dept: record.GetProperty("dept").GetString()!,
                Status: record.GetProperty("status").GetString()!));
        var counted = records
            .GroupBy(record => record)
            .Select(group => (group.Key.Month, group.Key.Dept, group.Key.Status, Days: group.Count()))
            .Order();

        var summary = Rows(await GetAsync($"/api/attendance/summary?from={from}&to={to}")).Order();

        Assert.Equal(counted, summary);
    }

    [Theory]
    [InlineData("to=2026-12-31", "from")]
    [InlineData("from=2026-12-01", "to")]
    [InlineData("from=2026-12-01&to=31-12-2026", "to")]
    [InlineData("from=2026-12-10&to=2026-12-01", "from")]
    public async Task A_missing_or_invalid_period_is_a_400_naming_the_parameter(string query, string parameter)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync($"/api/attendance/summary?{query}", Ct);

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

    private static List<(string Month, string Dept, string Status, int Days)> Rows(JsonElement body) =>
    [
        .. body.GetProperty("rows").EnumerateArray().Select(row => (
            row.GetProperty("bulan").GetString()!,
            row.GetProperty("dept").GetString()!,
            row.GetProperty("status").GetString()!,
            row.GetProperty("jumlahHari").GetInt32())),
    ];
}
