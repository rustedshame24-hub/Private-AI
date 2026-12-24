using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MaintenanceSimulator.Tests;

/// <summary>The simulator does not start with a token anyone could guess.</summary>
public sealed class StartupTests
{
    [Theory]
    [InlineData("")]
    [InlineData("too-short")]
    public void Without_a_long_enough_token_the_simulator_does_not_start(string token)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(
            builder => builder.UseSetting("Maintenance:ApiToken", token));

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("Maintenance:ApiToken", error.Message, StringComparison.Ordinal);
    }
}
