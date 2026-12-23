using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MaintenanceSimulator.Tests;

/// <summary>The simulator in memory, with a token only these tests know.</summary>
public sealed class SimulatorFactory : WebApplicationFactory<Program>
{
    public const string Token = "test-token-0123456789abcdef0123456789abcdef";

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("Maintenance:ApiToken", Token);
}
