using Microsoft.AspNetCore.Mvc.Testing;

namespace HrSimulator.Tests;

/// <summary>The dummy HR system does not start with a key anyone could guess.</summary>
public sealed class StartupTests
{
    [Theory]
    [InlineData("")]
    [InlineData("too-short")]
    public void Without_a_long_enough_key_the_simulator_does_not_start(string key)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseSetting("Hr:ApiKey", key));

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("Hr:ApiKey", error.Message, StringComparison.Ordinal);
    }
}
