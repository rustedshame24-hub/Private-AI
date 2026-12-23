using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace HrSimulator.Tests;

/// <summary>Every call to the dummy HR system shows up as one log line, so a chat's API calls are visible.</summary>
public sealed class CallLogTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Each_call_is_logged_with_its_query_status_and_duration()
    {
        var lines = new CapturingLoggerProvider();
        using var client = factory
            .WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(lines)))
            .CreateClient();

        using var ok = await client.GetAsync("/api/attendance?nik=K-001&from=2026-12-01", TestContext.Current.CancellationToken);
        using var invalid = await client.GetAsync("/api/attendance?from=kemarin", TestContext.Current.CancellationToken);

        var calls = lines.Messages.Where(message => message.Category == "HrSimulator.CallLog").Select(message => message.Text).ToList();
        Assert.Equal(2, calls.Count);
        Assert.Matches(@"^GET /api/attendance\?nik=K-001&from=2026-12-01 -> 200 in \d+ ms$", calls[0]);
        Assert.Matches(@"^GET /api/attendance\?from=kemarin -> 400 in \d+ ms$", calls[1]);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, string Text)> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Messages);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger(string category, ConcurrentQueue<(string, string)> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            messages.Enqueue((category, formatter(state, exception)));
    }
}
