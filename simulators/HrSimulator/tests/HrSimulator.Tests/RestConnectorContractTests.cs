using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace HrSimulator.Tests;

/// <summary>
/// Contract between the connector files of attendance and employees and this dummy: the feed is registered exactly as the
/// API registers it, and only its network is swapped for the in-memory dummy. A renamed field or a changed format on
/// either side fails here instead of in a chat.
/// </summary>
public sealed class RestConnectorContractTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private const string Attendance = "attendance";
    private const string Employees = "employees";

    private static readonly DateOnly December1 = new(2026, 12, 1);
    private static readonly DateOnly December31 = new(2026, 12, 31);

    private static readonly string CustomerFolder = Path.Combine(RepositoryRoot(), "customers", "demo");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Employees ---

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(100)]
    public async Task Every_employee_comes_through_whatever_the_size_of_the_pages(int rowsPerPage)
    {
        var (definition, data) = Read(Employees, catalog => catalog.Data);

        var rows = await FetchAsync(definition, data with { Paging = data.Paging! with { RowsPerPage = rowsPerPage } });

        Assert.Equal(["K-001", "K-002", "K-003", "K-004", "K-005", "K-006"], rows.Select(row => row.Text("nik")));
        Assert.All(rows, row => Assert.NotNull(row.Date("tglLahir")));
    }

    /// <summary>Attendance fetches the same list, for questions by education, city and age.</summary>
    [Theory]
    [InlineData(Employees)]
    [InlineData(Attendance)]
    public async Task An_employee_is_read_with_every_detail(string file)
    {
        var (definition, data) = Read(file, catalog => catalog.Join?.Data ?? catalog.Data);

        var siti = Assert.Single(await FetchAsync(definition, data), row => row.Text("nik") == "K-002");

        Assert.Equal(("D3", "Cikarang", new DateOnly(1995, 7, 3)), (siti.Text("pendidikan"), siti.Text("kota"), siti.Date("tglLahir")));
        if (file == Employees)
        {
            Assert.Equal(
                ("Siti Aminah", "Produksi", "D3 Teknik Kimia, Politeknik Negeri Bandung", new DateOnly(2020, 7, 13), "Jl. Melati Raya No. 8, Cikarang"),
                (siti.Text("nama"), siti.Text("dept"), siti.Text("lulusan"), siti.Date("tglMasuk"), siti.Text("alamat")));
        }
    }

    // --- Attendance ---

    [Fact]
    public async Task Every_day_of_a_month_comes_through()
    {
        var rows = await DaysAsync(December1, December31);

        Assert.Equal(6 * 14, rows.Count);
        var budi = Assert.Single(rows, row => row.Text("nik") == "K-001" && row.Date("tgl") == new DateOnly(2026, 12, 2));
        Assert.Equal(
            ("Budi Santoso", "Produksi", new TimeOnly(8, 25), new TimeOnly(17, 20), "Hadir"),
            (budi.Text("nama"), budi.Text("dept"), budi.Time("in"), budi.Time("out"), budi.Text("status")));
    }

    [Fact]
    public async Task A_missing_clock_out_and_the_sick_and_leave_days_come_through()
    {
        var rows = await DaysAsync(December1, December31);

        Assert.Null(rows.Single(row => row.Text("nik") == "K-005" && row.Date("tgl") == new DateOnly(2026, 12, 7)).Time("out"));
        Assert.Equal([("K-002", 3), ("K-002", 4)], rows.Where(row => row.Text("status") == "Sakit").Select(row => (row.Text("nik")!, row.Date("tgl")!.Value.Day)));
        Assert.Equal(3, rows.Count(row => row.Text("status") == "Cuti"));
    }

    [Fact]
    public async Task A_period_without_attendance_reads_as_nothing() =>
        Assert.Empty(await DaysAsync(new DateOnly(2026, 1, 12), new DateOnly(2026, 1, 12)));

    [Fact]
    public async Task The_summary_comes_through_per_month_department_and_status() => Assert.Equal(
        [
            ("2026-12", "Gudang", "Hadir", 27), ("2026-12", "Gudang", "Cuti", 1),
            ("2026-12", "Produksi", "Hadir", 26), ("2026-12", "Produksi", "Sakit", 2),
            ("2026-12", "Quality Control", "Hadir", 26), ("2026-12", "Quality Control", "Cuti", 2),
        ],
        await CountsAsync(new DateOnly(2026, 1, 1), December31));

    /// <summary>
    /// What Private AI reads from the summary equals what it counts from the day-by-day records. Run against the real
    /// HR system, this shows whether its summary can be trusted for long periods.
    /// </summary>
    [Fact]
    public async Task The_summary_equals_counting_the_days()
    {
        var (first, last) = (new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 11));

        var counted = (await DaysAsync(first, last))
            .GroupBy(row => (Month: row.Date("tgl")!.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture), Department: row.Text("dept")!, Status: row.Text("status")!))
            .Select(group => (group.Key.Month, group.Key.Department, group.Key.Status, Days: group.Count()));

        Assert.Equal(counted.Order(), (await CountsAsync(first, last)).Order());
    }

    [Theory]
    [InlineData(Employees)]
    [InlineData(Attendance)]
    public async Task A_wrong_key_is_refused(string file)
    {
        var (definition, data) = Read(file, catalog => catalog.Data);

        var error = await Assert.ThrowsAsync<RemoteToolServerException>(
            () => FetchAsync(definition, data, data.Period is null ? null : (December1, December31), key: "another-key"));

        Assert.Equal(RemoteToolServerError.Unauthorized, error.Error);
    }

    private Task<IReadOnlyList<RestRow>> DaysAsync(DateOnly first, DateOnly last)
    {
        var (definition, data) = Read(Attendance, catalog => catalog.Data);
        return FetchAsync(definition, data, (first, last));
    }

    private async Task<IEnumerable<(string Month, string Department, string Status, int Days)>> CountsAsync(DateOnly first, DateOnly last)
    {
        var (definition, data) = Read(Attendance, catalog => catalog.Rollup!.Catalog.Data);
        var rows = await FetchAsync(definition, data, (first, last));
        return rows.Select(row => (row.Text("bulan")!, row.Text("dept")!, row.Text("status")!, row.Number("jumlahHari")!.Value));
    }

    /// <summary>A connector file of the demo customer, and one of the lists it fetches.</summary>
    private static (RestConnectorDefinition Definition, RestData Data) Read(string file, Func<RestCatalog, string> list)
    {
        var name = $"{file}.json";
        var definition = RestConnectorReader.Read(
            name, File.ReadAllText(Path.Combine(CustomerFolder, "connectors", name)), path => File.ReadAllText(Path.Combine(CustomerFolder, path)));
        return (definition, definition.Data[list(definition.Catalog)]);
    }

    private async Task<IReadOnlyList<RestRow>> FetchAsync(
        RestConnectorDefinition definition, RestData data, (DateOnly First, DateOnly Last)? period = null, string key = SimulatorFactory.Key)
    {
        await using var provider = BuildServices(key);
        return (await provider.GetRequiredService<IRestRowFeed>().FetchAllAsync(definition, data, period, Ct)).Rows;
    }

    private ServiceProvider BuildServices(string key)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new(ConnectorFiles.TokenSetting(Attendance), key), new(ConnectorFiles.TokenSetting(Employees), key)])
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddConnectors([], new HashSet<SourceId>());
        services.AddHttpClient(RestRowFeed.HttpClientName).ConfigurePrimaryHttpMessageHandler(factory.Server.CreateHandler);
        return services.BuildServiceProvider();
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PrivateAI.sln")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("PrivateAI.sln was not found above the test output.");
    }
}
