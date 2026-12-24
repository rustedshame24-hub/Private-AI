using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace MaintenanceSimulator.Tests;

/// <summary>
/// Every call to the simulator shows up as one log line, so a chat's calls are visible: the HTTP request, and for
/// the MCP door also the tool with its arguments.
/// </summary>
public sealed class CallLogTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_rest_call_is_logged_with_its_query_status_and_duration()
    {
        var lines = new CapturingLoggerProvider();
        using var client = Logged(lines).CreateClient();

        using var ok = await client.GetAsync("/api/work-orders?status=open", Ct);
        using var refused = await client.GetAsync("/api/work-orders?status=libur", Ct);

        var calls = lines.Texts("MaintenanceSimulator.CallLog");
        Assert.Equal(2, calls.Count);
        Assert.Matches(@"^GET /api/work-orders\?status=open -> 200 in \d+ ms$", calls[0]);
        Assert.Matches(@"^GET /api/work-orders\?status=libur -> 400 in \d+ ms$", calls[1]);
    }

    [Fact]
    public async Task Each_tool_call_is_logged_with_its_arguments_and_how_many_rows_it_returned()
    {
        var lines = new CapturingLoggerProvider();
        await using var client = await McpTestClient.ConnectAsync(Logged(lines), Ct);

        await client.CallToolAsync(
            "list_spare_parts", new Dictionary<string, object?> { ["asset"] = "M-07", ["below_minimum"] = true }, cancellationToken: Ct);

        var call = Assert.Single(lines.Texts("MaintenanceSimulator.ToolCallLog"));
        Assert.Matches(@"^list_spare_parts\(asset=M-07, below_minimum=true\) -> 2 rows in \d+ ms$", call);
    }

    [Fact]
    public async Task A_refused_tool_call_is_logged_as_a_warning_with_the_reason()
    {
        var lines = new CapturingLoggerProvider();
        await using var client = await McpTestClient.ConnectAsync(Logged(lines), Ct);

        await client.CallToolAsync("list_work_orders", new Dictionary<string, object?> { ["status"] = "libur" }, cancellationToken: Ct);

        var line = Assert.Single(lines.Messages, message => message.Category == "MaintenanceSimulator.ToolCallLog");
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.StartsWith("list_work_orders(status=libur) refused: Unknown status 'libur'.", line.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(lines.Messages, message => message.Level >= LogLevel.Error);
    }

    private WebApplicationFactory<Program> Logged(CapturingLoggerProvider lines) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(lines)));

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, LogLevel Level, string Text)> Messages { get; } = new();

        public List<string> Texts(string category) =>
            [.. Messages.Where(message => message.Category == category).Select(message => message.Text)];

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Messages);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger(string category, ConcurrentQueue<(string, LogLevel, string)> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            messages.Enqueue((category, logLevel, formatter(state, exception)));
    }
}
