extern alias HrSim;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure.HrApi;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Employees;

namespace PrivateAI.QualityTests.Attendance;

/// <summary>The dummy HR system in memory, with a key only these tests know, so no process needs to be started.</summary>
internal sealed class HrSystem : WebApplicationFactory<HrSim::Program>
{
    private static readonly string Key = $"quality-{Guid.NewGuid():N}";

    /// <summary>Lets the API under test ask this HR system; its adapter stays the real one.</summary>
    public void Connect(IServiceCollection services)
    {
        services.Configure<HrApiOptions>(options => options.ApiKey = Key);
        foreach (var client in new[] { nameof(IAttendanceFeed), nameof(IEmployeeFeed) })
        {
            services.AddHttpClient(client).ConfigurePrimaryHttpMessageHandler(Server.CreateHandler);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("Hr:ApiKey", Key);
}
