using PrivateAI.Application.Snapshots;
using PrivateAI.Infrastructure.Snapshots;

namespace PrivateAI.UnitTests.Application.Snapshots;

/// <summary>
/// The daily cache in front of a source such as the HR system's employees: asked once a day, an earlier copy when the
/// source is down, and one call to the source when questions arrive together.
/// </summary>
public sealed class SnapshotCacheTests
{
    private const string Key = "employees";

    private static readonly DateTimeOffset Saturday = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    private readonly UtcClock _clock = new(Saturday);
    private readonly SnapshotOptions _options = new() { RetryAfter = TimeSpan.FromMinutes(5) };
    private readonly InMemorySnapshotStore _store = new();
    private int _fetches;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_source_is_asked_once_a_day()
    {
        var cache = CreateCache();

        var first = await cache.GetAsync(Key, Fetch("a"), Ct);
        _clock.Now = Saturday.AddHours(5);
        var later = await cache.GetAsync(Key, Fetch("b"), Ct);

        Assert.Equal(1, _fetches);
        Assert.Equal(["a"], later.Items);
        Assert.Same(first, later);
        Assert.False(later.IsStale);
    }

    [Fact]
    public async Task The_first_request_of_a_new_day_asks_the_source_again()
    {
        var cache = CreateCache();
        await cache.GetAsync(Key, Fetch("a"), Ct);

        _clock.Now = Saturday.AddDays(1);
        var next = await cache.GetAsync(Key, Fetch("b"), Ct);

        Assert.Equal(2, _fetches);
        Assert.Equal(["b"], next.Items);
        Assert.Equal(Saturday.AddDays(1), next.FetchedAt);
    }

    [Fact]
    public async Task When_the_source_fails_the_earlier_copy_is_given_as_stale()
    {
        var cache = CreateCache();
        await cache.GetAsync(Key, Fetch("a"), Ct);

        _clock.Now = Saturday.AddDays(1);
        var stale = await cache.GetAsync(Key, Failing(), Ct);

        Assert.True(stale.IsStale);
        Assert.Equal(["a"], stale.Items);
        Assert.Equal(Saturday, stale.FetchedAt);
    }

    [Fact]
    public async Task A_failed_source_is_not_asked_again_until_the_retry_time_has_passed()
    {
        var cache = CreateCache();
        await cache.GetAsync(Key, Fetch("a"), Ct);
        _clock.Now = Saturday.AddDays(1);
        await cache.GetAsync(Key, Failing(), Ct);

        _clock.Now += TimeSpan.FromMinutes(4);
        var stillStale = await cache.GetAsync(Key, Fetch("b"), Ct);
        _clock.Now += TimeSpan.FromMinutes(2);
        var fresh = await cache.GetAsync(Key, Fetch("c"), Ct);

        Assert.True(stillStale.IsStale);
        Assert.Equal(["a"], stillStale.Items);
        Assert.False(fresh.IsStale);
        Assert.Equal(["c"], fresh.Items);
        Assert.Equal(3, _fetches);
    }

    [Fact]
    public async Task Without_an_earlier_copy_the_sources_failure_is_passed_on()
    {
        var cache = CreateCache();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync(Key, Failing(), Ct));

        Assert.Equal("source down", error.Message);
    }

    [Fact]
    public async Task A_cancelled_request_is_cancelled_rather_than_given_a_stale_copy()
    {
        var cache = CreateCache();
        await cache.GetAsync(Key, Fetch("a"), Ct);
        _clock.Now = Saturday.AddDays(1);
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.GetAsync<string>(
            Key,
            _ =>
            {
                cancellation.Cancel();
                throw new OperationCanceledException(cancellation.Token);
            },
            cancellation.Token));
    }

    [Fact]
    public async Task Requests_that_arrive_together_ask_the_source_once()
    {
        var cache = CreateCache();
        var release = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<IReadOnlyList<string>> Slow(CancellationToken _)
        {
            Interlocked.Increment(ref _fetches);
            return release.Task;
        }

        var first = cache.GetAsync(Key, Slow, Ct);
        var second = cache.GetAsync(Key, Slow, Ct);
        release.SetResult(["a"]);
        var snapshots = await Task.WhenAll(first, second);

        Assert.Equal(1, _fetches);
        Assert.All(snapshots, snapshot => Assert.Equal(["a"], snapshot.Items));
    }

    [Fact]
    public async Task Each_key_has_its_own_copy()
    {
        var cache = CreateCache();

        await cache.GetAsync("employees", Fetch("a"), Ct);
        var other = await cache.GetAsync("attendance:2026-12", Fetch("b"), Ct);

        Assert.Equal(2, _fetches);
        Assert.Equal(["b"], other.Items);
    }

    private SnapshotCache CreateCache() => new(_store, _options, _clock);

    private Func<CancellationToken, Task<IReadOnlyList<string>>> Fetch(params string[] items) => _ =>
    {
        _fetches++;
        return Task.FromResult<IReadOnlyList<string>>(items);
    };

    private Func<CancellationToken, Task<IReadOnlyList<string>>> Failing() => _ =>
    {
        _fetches++;
        return Task.FromException<IReadOnlyList<string>>(new InvalidOperationException("source down"));
    };

    /// <summary>A clock whose local time zone is UTC, so the day changes at the same moment wherever the tests run.</summary>
    private sealed class UtcClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
