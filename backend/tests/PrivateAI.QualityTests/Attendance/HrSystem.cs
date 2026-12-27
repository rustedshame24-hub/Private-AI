extern alias HrSim;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.Infrastructure.HrApi;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Attendance;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Attendance;

/// <summary>
/// The dummy HR system in memory, with a key only these tests know, so no process needs to be started; and a customer that
/// asks it both ways: attendance through the code, employees through the demo customer's connector file.
/// </summary>
internal sealed class HrSystem : WebApplicationFactory<HrSim::Program>
{
    /// <summary>The id of the employees' connector.</summary>
    public static readonly SourceId Employees = new("employees");

    private static readonly string Key = $"quality-{Guid.NewGuid():N}";

    private readonly TestCustomer _customer = new TestCustomer().WithDemoConnector(Employees.Value);

    /// <summary>The API's settings with the customer; add <paramref name="settings"/> of the test itself.</summary>
    public IReadOnlyDictionary<string, string?> Settings(IEnumerable<KeyValuePair<string, string?>> settings) =>
        new Dictionary<string, string?>(settings)
        {
            ["Customer:Folder"] = _customer.Folder,
            [ConnectorFiles.TokenSetting(Employees.Value)] = Key,
        };

    /// <summary>Lets the API under test ask this HR system; its adapters stay the real ones.</summary>
    public void Connect(IServiceCollection services)
    {
        services.Configure<HrApiOptions>(options => options.ApiKey = Key);
        foreach (var client in new[] { nameof(IAttendanceFeed), nameof(IEmployeeFeed), RestRowFeed.HttpClientName })
        {
            services.AddHttpClient(client).ConfigurePrimaryHttpMessageHandler(Server.CreateHandler);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("Hr:ApiKey", Key);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _customer.Dispose();
        }
    }
}
