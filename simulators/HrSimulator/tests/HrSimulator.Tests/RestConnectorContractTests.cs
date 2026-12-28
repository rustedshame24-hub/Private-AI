using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace HrSimulator.Tests;

/// <summary>
/// Contract between the employees' connector file and this dummy: the same data comes through as through the HR adapter,
/// which attendance still asks for the employees, whatever the size of the pages.
/// </summary>
public sealed class RestConnectorContractTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private const string FileName = "employees.json";

    private static readonly string CustomerFolder = Path.Combine(RepositoryRoot(), "customers", "demo");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(100)]
    public async Task Every_employee_comes_through_with_the_same_details_as_before(int rowsPerPage)
    {
        await using var provider = BuildServices(SimulatorFactory.Key);
        var before = await provider.GetRequiredService<IEmployeeFeed>().FetchAllAsync(Ct);

        var rows = await FetchAsync(provider, rowsPerPage);

        Assert.Equal(before, rows.Select(row => new Employee(
            row.Text("nik")!, row.Text("nama")!, row.Text("dept")!, row.Text("lulusan"), row.Date("tglMasuk"),
            row.Text("alamat"), row.Date("tglLahir"), row.Text("kota"), row.Text("pendidikan"))));
    }

    [Fact]
    public async Task A_wrong_key_is_refused()
    {
        await using var provider = BuildServices("another-key");

        var error = await Assert.ThrowsAsync<RemoteToolServerException>(() => FetchAsync(provider, rowsPerPage: 100));

        Assert.Equal(RemoteToolServerError.Unauthorized, error.Error);
    }

    private static async Task<IReadOnlyList<RestRow>> FetchAsync(ServiceProvider provider, int rowsPerPage)
    {
        var definition = RestConnectorReader.Read(
            FileName, File.ReadAllText(Path.Combine(CustomerFolder, "connectors", FileName)), path => File.ReadAllText(Path.Combine(CustomerFolder, path)));
        var data = definition.Data[definition.Catalog.Data];
        return (await provider.GetRequiredService<IRestRowFeed>().FetchAllAsync(
            definition, data with { Paging = data.Paging! with { RowsPerPage = rowsPerPage } }, period: null, Ct)).Rows;
    }

    private ServiceProvider BuildServices(string key)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("HrApi:ApiKey", key), new(ConnectorFiles.TokenSetting("employees"), key)])
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHrAttendanceApi(configuration);
        services.AddConnectors([], new HashSet<SourceId>());
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(factory.Server.CreateHandler));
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
