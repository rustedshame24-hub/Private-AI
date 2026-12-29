extern alias HrSim;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Attendance;

/// <summary>
/// The dummy HR system in memory, with a key only these tests know, so no process needs to be started; and a customer that
/// asks it through the demo customer's connector files for attendance and employees.
/// </summary>
internal sealed class HrSystem : WebApplicationFactory<HrSim::Program>
{
    /// <summary>The ids of its connectors.</summary>
    public static readonly SourceId Attendance = new("attendance");
    public static readonly SourceId Employees = new("employees");

    private static readonly string Key = $"quality-{Guid.NewGuid():N}";

    private readonly TestCustomer _customer = new TestCustomer().WithDemoConnector(Attendance.Value).WithDemoConnector(Employees.Value);

    /// <summary>Connects the demo customer's maintenance system as well; the test itself says where it is and gives its token.</summary>
    public HrSystem WithMaintenance()
    {
        _customer.WithDemoConnector("maintenance");
        return this;
    }

    /// <summary>The API's settings with the customer; add <paramref name="settings"/> of the test itself.</summary>
    public IReadOnlyDictionary<string, string?> Settings(IEnumerable<KeyValuePair<string, string?>> settings) =>
        new Dictionary<string, string?>(settings)
        {
            ["Customer:Folder"] = _customer.Folder,
            [ConnectorFiles.TokenSetting(Attendance.Value)] = Key,
            [ConnectorFiles.TokenSetting(Employees.Value)] = Key,
        };

    /// <summary>Lets the API under test ask this HR system; its adapter stays the real one.</summary>
    public void Connect(IServiceCollection services) =>
        services.AddHttpClient(RestRowFeed.HttpClientName).ConfigurePrimaryHttpMessageHandler(Server.CreateHandler);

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
