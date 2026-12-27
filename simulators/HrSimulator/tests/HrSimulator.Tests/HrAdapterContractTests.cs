using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Employees;

namespace HrSimulator.Tests;

/// <summary>
/// Contract between Private AI's HR adapter and this dummy: the adapter is registered exactly as the API
/// registers it, and only its network is swapped for the in-memory dummy. A renamed field or a changed
/// format on either side fails here instead of in a chat.
/// </summary>
public sealed class HrAdapterContractTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private static readonly DateOnly December1 = new(2026, 12, 1);
    private static readonly DateOnly December18 = new(2026, 12, 18);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_missing_clock_out_and_the_sick_and_leave_days_come_through()
    {
        var records = await FeedAsync(feed => feed.FetchAsync(December1, December18, Ct));

        Assert.Null(records.Single(record => record is { EmployeeNumber: "K-005", Date.Day: 7 }).ClockOut);
        Assert.Equal(
            [("K-002", 3), ("K-002", 4)],
            records.Where(record => record.Status == AttendanceStatus.Sick).Select(record => (record.EmployeeNumber, record.Date.Day)));
        Assert.Equal(3, records.Count(record => record.Status == AttendanceStatus.Leave));
    }

    [Fact]
    public async Task A_period_without_attendance_reads_as_nothing()
    {
        var day = new DateOnly(2026, 1, 12);

        Assert.Empty(await FeedAsync(feed => feed.FetchAsync(day, day, Ct)));
    }

    [Fact]
    public async Task The_feed_reads_every_dummy_record_of_a_month()
    {
        var records = await FeedAsync(feed => feed.FetchAsync(December1, new DateOnly(2026, 12, 31), Ct));

        Assert.Equal(6 * 14, records.Count);
        Assert.Equal(
            new AttendanceRecord("K-001", "Budi Santoso", "Produksi", new DateOnly(2026, 12, 2), new(8, 25), new(17, 20), AttendanceStatus.Present),
            records.Single(record => record is { EmployeeNumber: "K-001", Date.Day: 2 }));
    }

    [Fact]
    public async Task The_feed_reads_the_summary_per_month_department_and_status()
    {
        var rows = await FeedAsync(feed => feed.FetchSummaryAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), Ct));

        Assert.Equal(
            [
                new AttendanceSummaryRow(December1, "Gudang", AttendanceStatus.Present, 27),
                new AttendanceSummaryRow(December1, "Gudang", AttendanceStatus.Leave, 1),
                new AttendanceSummaryRow(December1, "Produksi", AttendanceStatus.Present, 26),
                new AttendanceSummaryRow(December1, "Produksi", AttendanceStatus.Sick, 2),
                new AttendanceSummaryRow(December1, "Quality Control", AttendanceStatus.Present, 26),
                new AttendanceSummaryRow(December1, "Quality Control", AttendanceStatus.Leave, 2),
            ],
            rows);
    }

    /// <summary>
    /// What Private AI reads from the summary equals what it counts from the day-by-day records. Run against the real
    /// HR system, this shows whether its summary can be trusted for long periods.
    /// </summary>
    [Fact]
    public async Task The_summary_read_by_the_feed_equals_counting_the_records_it_reads()
    {
        var (first, last) = (new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 11));
        var records = await FeedAsync(feed => feed.FetchAsync(first, last, Ct));

        var summary = await FeedAsync(feed => feed.FetchSummaryAsync(first, last, Ct));

        var counted = records
            .GroupBy(record => (Month: new DateOnly(record.Date.Year, record.Date.Month, 1), record.Department, record.Status))
            .Select(group => new AttendanceSummaryRow(group.Key.Month, group.Key.Department, group.Key.Status, group.Count()));
        Assert.Equal(counted.OrderBy(row => row.ToString(), StringComparer.Ordinal), summary.OrderBy(row => row.ToString(), StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_employee_is_read_with_every_detail()
    {
        var employee = Assert.Single(await FetchEmployeesAsync(), employee => employee.EmployeeNumber == "K-002");

        Assert.Equal(
            new Employee(
                "K-002", "Siti Aminah", "Produksi", "D3 Teknik Kimia, Politeknik Negeri Bandung", new DateOnly(2020, 7, 13), "Jl. Melati Raya No. 8, Cikarang",
                new DateOnly(1995, 7, 3), "Cikarang", "D3"),
            employee);
    }

    [Fact]
    public async Task Every_employee_comes_through_in_one_call_and_every_one_can_be_read()
    {
        var employees = await FetchEmployeesAsync();

        Assert.Equal(["K-001", "K-002", "K-003", "K-004", "K-005", "K-006"], employees.Select(employee => employee.EmployeeNumber));
        Assert.All(employees, employee => Assert.NotNull(employee.BirthDate));
    }

    private async Task<T> FeedAsync<T>(Func<IAttendanceFeed, Task<T>> fetch)
    {
        await using var provider = BuildServices();
        return await fetch(provider.GetRequiredService<IAttendanceFeed>());
    }

    private async Task<IReadOnlyList<Employee>> FetchEmployeesAsync()
    {
        await using var provider = BuildServices();
        return await provider.GetRequiredService<IEmployeeFeed>().FetchAllAsync(Ct);
    }

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHrAttendanceApi(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["HrApi:ApiKey"] = SimulatorFactory.Key })
            .Build());
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(factory.Server.CreateHandler));
        return services.BuildServiceProvider();
    }
}
