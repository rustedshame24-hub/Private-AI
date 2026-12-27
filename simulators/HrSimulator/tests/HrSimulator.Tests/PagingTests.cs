using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace HrSimulator.Tests;

/// <summary>
/// Lists can be asked for one page at a time with page (the first is 1) and pageSize. The pages together are the whole
/// list, in the same order; the last one holds fewer rows than its size, or none.
/// </summary>
public sealed class PagingTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private const int AllAttendance = 6 * 14;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("page=1&pageSize=4", "K-001,K-002,K-003,K-004")]
    [InlineData("page=2&pageSize=4", "K-005,K-006")]
    [InlineData("page=3&pageSize=4", "")]
    [InlineData("page=2&pageSize=3", "K-004,K-005,K-006")]
    [InlineData("page=3&pageSize=3", "")]
    [InlineData("page=2147483647&pageSize=500", "")]
    [InlineData("pageSize=2", "K-001,K-002")]
    [InlineData("page=1", "K-001,K-002,K-003,K-004,K-005,K-006")]
    public async Task Employees_come_one_page_at_a_time(string paging, string expected)
    {
        var employees = await GetAsync($"/api/employees?{paging}");

        Assert.Equal(expected, string.Join(",", employees.EnumerateArray().Select(employee => employee.GetProperty("nik").GetString())));
    }

    [Fact]
    public async Task A_page_is_taken_from_the_filtered_employees()
    {
        var employees = await GetAsync("/api/employees?kota=Bekasi&page=2&pageSize=2");

        Assert.Equal("K-006", Assert.Single(employees.EnumerateArray()).GetProperty("nik").GetString());
    }

    [Fact]
    public async Task The_pages_of_the_attendance_together_are_the_whole_list()
    {
        const int size = 25;
        var whole = Keys(await GetAsync("/api/attendance"));

        List<int> sizes = [];
        List<string> paged = [];
        for (var page = 1; page <= 4; page++)
        {
            var body = await GetAsync($"/api/attendance?page={page}&pageSize={size}");
            var keys = Keys(body);
            sizes.Add(keys.Count);
            paged.AddRange(keys);
            Assert.Equal(AllAttendance, body.GetProperty("total").GetInt32()); // of every page together
        }

        Assert.Equal([25, 25, 25, 9], sizes);
        Assert.Equal(whole, paged);
    }

    [Theory]
    [InlineData("/api/employees", "page=0", "page")]
    [InlineData("/api/employees", "page=dua", "page")]
    [InlineData("/api/employees", "pageSize=0", "pageSize")]
    [InlineData("/api/employees", "pageSize=501", "pageSize")]
    [InlineData("/api/attendance", "page=-1", "page")]
    [InlineData("/api/attendance", "page=1&pageSize=semua", "pageSize")]
    public async Task An_invalid_page_is_a_400_naming_the_parameter(string path, string paging, string parameter)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync($"{path}?{paging}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty(parameter, out _), problem.ToString());
    }

    private async Task<JsonElement> GetAsync(string path)
    {
        using var client = factory.CreateClient();
        return await client.GetFromJsonAsync<JsonElement>(path, Ct);
    }

    private static List<string> Keys(JsonElement body) =>
        [.. body.GetProperty("records").EnumerateArray().Select(record => $"{record.GetProperty("tgl").GetString()} {record.GetProperty("nik").GetString()}")];
}
