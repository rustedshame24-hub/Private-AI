using Microsoft.Extensions.Logging;
using PrivateAI.API.Diagnostics;
using PrivateAI.Infrastructure.Persistence.Logs;
using PrivateAI.UnitTests.Api.Pipeline;
using static PrivateAI.UnitTests.Infrastructure.LogBufferTests;

namespace PrivateAI.UnitTests.Api;

/// <summary>Saves the log rows behind the answers' back, and never lets a database that is down be noticed there.</summary>
public sealed class LogWriterTests
{
    private readonly LogBuffer _waiting = new(capacity: 3);
    private readonly Store _store = new();
    private readonly RecordingLogger<LogWriter> _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rows_are_saved_while_it_runs()
    {
        using var writer = new LogWriter(_waiting, _store, _logger);
        await writer.StartAsync(Ct);

        _waiting.Add(Row("1"));
        await _store.WaitForAsync(1);
        _waiting.Add(Row("2"));
        await _store.WaitForAsync(2);

        await writer.StopAsync(Ct);
        Assert.Equal(["1", "2"], Operations(_store.Saved));
        Assert.Empty(_logger.Lines);
    }

    /// <summary>The last question before a restart is often the one somebody asks about.</summary>
    [Fact]
    public async Task What_is_still_waiting_is_saved_when_the_application_stops()
    {
        using var writer = new LogWriter(_waiting, _store, _logger);
        await writer.StartAsync(Ct);
        _store.Holds = new TaskCompletionSource();
        _waiting.Add(Row("1"));
        await _store.WaitForAskedAsync(1);
        _waiting.Add(Row("2"));

        var stopping = writer.StopAsync(Ct);
        _store.Holds.SetResult();
        await stopping;

        Assert.Equal(["1", "2"], Operations(_store.Saved));
    }

    [Fact]
    public async Task Rows_that_cannot_be_saved_are_a_warning_and_the_next_are_saved()
    {
        using var writer = new LogWriter(_waiting, _store, _logger);
        _store.Failure = new InvalidOperationException("The database is down.");
        await writer.StartAsync(Ct);
        _waiting.Add(Row("1"));
        await _store.WaitForAskedAsync(1);
        _store.Failure = null;

        _waiting.Add(Row("2"));
        await _store.WaitForAsync(1);
        await writer.StopAsync(Ct);

        Assert.Equal(["2"], Operations(_store.Saved));
        Assert.Equal((LogLevel.Warning, "1 rows of the diagnostic log could not be saved and are lost"), _logger.Lines.Select(line => (line.Level, line.Text)).Single());
    }

    [Fact]
    public async Task Rows_that_made_room_for_newer_ones_are_a_warning()
    {
        foreach (var operation in (string[])["1", "2", "3", "4", "5"])
        {
            _waiting.Add(Row(operation));
        }

        using var writer = new LogWriter(_waiting, _store, _logger);
        await writer.StartAsync(Ct);
        await _store.WaitForAsync(3);
        await writer.StopAsync(Ct);

        Assert.Equal((LogLevel.Warning, "2 rows of the diagnostic log were dropped: they came faster than they could be saved"), _logger.Lines.Select(line => (line.Level, line.Text)).Single());
    }

    private sealed class Store : ILogStore
    {
        private readonly Lock _gate = new();
        private readonly List<LogEntry> _saved = [];
        private int _asked;

        public Exception? Failure { get; set; }

        /// <summary>What saving waits for; nothing when null.</summary>
        public TaskCompletionSource? Holds { get; set; }

        public IReadOnlyList<LogEntry> Saved
        {
            get
            {
                lock (_gate)
                {
                    return [.. _saved];
                }
            }
        }

        public async Task SaveAsync(IReadOnlyList<LogEntry> entries, CancellationToken cancellationToken)
        {
            var failure = Failure;
            Interlocked.Increment(ref _asked);
            await (Holds?.Task ?? Task.CompletedTask).WaitAsync(cancellationToken);
            if (failure is not null)
            {
                throw failure;
            }

            lock (_gate)
            {
                _saved.AddRange(entries);
            }
        }

        public Task WaitForAsync(int saved) => UntilAsync(() => Saved.Count >= saved);

        public Task WaitForAskedAsync(int times) => UntilAsync(() => Volatile.Read(ref _asked) >= times);

        private static async Task UntilAsync(Func<bool> isSo)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!isSo())
            {
                await Task.Delay(5, limit.Token);
            }
        }
    }
}
