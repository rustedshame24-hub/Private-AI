using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HrSimulator.Tests;

/// <summary>The dummy HR system in memory, with an API key only these tests know; its clients send that key.</summary>
public sealed class SimulatorFactory : WebApplicationFactory<Program>
{
    public const string KeyHeader = "X-Api-Key";

    public const string Key = "test-key-0123456789abcdef0123456789abcdef";

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("Hr:ApiKey", Key);

    protected override void ConfigureClient(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add(KeyHeader, Key);
    }
}
