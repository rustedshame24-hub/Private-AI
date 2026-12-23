using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure;

namespace PrivateAI.UnitTests.Infrastructure;

public sealed class ChatDatabaseRegistrationTests
{
    [Fact]
    public void Missing_connection_string_stops_startup_and_says_how_to_fix_it()
    {
        var emptyConfiguration = new ConfigurationBuilder().Build();

        var error = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddChatDatabase(emptyConfiguration));

        Assert.Contains("ConnectionStrings:ChatDb", error.Message, StringComparison.Ordinal);
        Assert.Contains("set-api-secrets.ps1", error.Message, StringComparison.Ordinal);
    }
}
