using Microsoft.Extensions.Configuration;

namespace PrivateAI.UnitTests.Api;

/// <summary>
/// The console log in the API's settings files. The id of a question is in the log's scopes, so a console that leaves
/// them out would show lines nobody can put together.
/// </summary>
public sealed class LoggingSettingsTests
{
    [Theory]
    [InlineData("Development", "simple")]
    [InlineData("Production", "json")] // for the customer's log tools: one object per line
    public void The_console_shows_the_id_of_the_question_with_every_line(string environment, string formatter)
    {
        var console = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile($"appsettings.{environment}.json")
            .Build()
            .GetSection("Logging:Console");

        Assert.Equal(formatter, console["FormatterName"]);
        Assert.True(console.GetValue<bool>("FormatterOptions:IncludeScopes"));
        Assert.False(string.IsNullOrWhiteSpace(console["FormatterOptions:TimestampFormat"]));
    }
}
