using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Application.Attendance;
using PrivateAI.Infrastructure;

namespace MockHrApi.Tests;

/// <summary>
/// Contract between Private AI's HR adapter and this dummy: the adapter is registered exactly as the API
/// registers it, and only its network is swapped for the in-memory dummy. A renamed field or a changed
/// format on either side fails here instead of in a chat.
/// </summary>
public sealed class HrAdapterContractTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly DateOnly December1 = new(2026, 12, 1);
    private static readonly DateOnly December18 = new(2026, 12, 18);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_late_arrival_is_read_with_its_times()
    {
        var day = new DateOnly(2026, 12, 2);

        var record = Assert.Single(await FindAsync(new AttendanceLookup("K-001", null, null, day, day)));

        Assert.Equal(
            new AttendanceRecord("K-001", "Budi Santoso", "Produksi", day, new(8, 25), new(17, 20), AttendanceStatus.Present),
            record);
    }

    [Fact]
    public async Task A_missing_clock_out_and_a_department_filter_come_through()
    {
        var day = new DateOnly(2026, 12, 7);

        var records = await FindAsync(new AttendanceLookup(null, null, "Gudang", day, day));

        Assert.Equal(["K-005", "K-006"], records.Select(record => record.EmployeeNumber));
        Assert.Null(records[0].ClockOut);
        Assert.NotNull(records[1].ClockOut);
    }

    [Fact]
    public async Task Part_of_a_name_finds_the_sick_days()
    {
        var records = await FindAsync(new AttendanceLookup(null, "siti", null, December1, December18));

        Assert.Equal(14, records.Count);
        Assert.All(records, record => Assert.Equal("Siti Aminah", record.EmployeeName));
        Assert.Equal(
            [new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 4)],
            records.Where(record => record.Status == AttendanceStatus.Sick).Select(record => record.Date));
    }

    [Fact]
    public async Task An_unknown_employee_number_finds_nothing()
    {
        var day = new DateOnly(2026, 1, 12);

        Assert.Empty(await FindAsync(new AttendanceLookup("0098383", null, null, day, day)));
    }

    [Fact]
    public async Task Every_dummy_record_can_be_read()
    {
        var records = await FindAsync(new AttendanceLookup(null, null, null, December1, December18));

        Assert.Equal(6 * 14, records.Count);
        Assert.Equal(2, records.Count(record => record.Status == AttendanceStatus.Sick));
        Assert.Equal(3, records.Count(record => record.Status == AttendanceStatus.Leave));
    }

    [Fact]
    public async Task An_employee_is_read_with_every_detail()
    {
        var employee = Assert.Single(await FindEmployeesAsync(new EmployeeLookup("K-002", null, null)));

        Assert.Equal(
            new Employee(
                "K-002", "Siti Aminah", "Produksi", "D3 Teknik Kimia, Politeknik Negeri Bandung", new DateOnly(2020, 7, 13), "Jl. Melati Raya No. 8, Cikarang",
                new DateOnly(1995, 7, 3), "Cikarang", "D3"),
            employee);
    }

    [Fact]
    public async Task Employees_of_a_department_come_through_and_every_one_can_be_read()
    {
        Assert.Equal(["K-005", "K-006"], (await FindEmployeesAsync(new EmployeeLookup(null, null, "Gudang"))).Select(employee => employee.EmployeeNumber));
        Assert.Equal(6, (await FindEmployeesAsync(new EmployeeLookup(null, null, null))).Count);
    }

    [Fact]
    public async Task City_and_education_level_are_passed_on_to_the_HR_system()
    {
        var employees = await FindEmployeesAsync(new EmployeeLookup(null, null, null, City: "Bekasi", EducationLevel: "D3"));

        Assert.Equal(["K-006"], employees.Select(employee => employee.EmployeeNumber));
    }

    private async Task<IReadOnlyList<AttendanceRecord>> FindAsync(AttendanceLookup lookup)
    {
        await using var provider = BuildServices();
        return await provider.GetRequiredService<IAttendanceSource>().FindAsync(lookup, Ct);
    }

    private async Task<IReadOnlyList<Employee>> FindEmployeesAsync(EmployeeLookup lookup)
    {
        await using var provider = BuildServices();
        return await provider.GetRequiredService<IAttendanceSource>().FindEmployeesAsync(lookup, Ct);
    }

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHrAttendanceApi(new ConfigurationBuilder().Build());
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(factory.Server.CreateHandler));
        return services.BuildServiceProvider();
    }
}
