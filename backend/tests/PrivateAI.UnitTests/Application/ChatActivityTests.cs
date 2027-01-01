using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Application;

public sealed class ChatActivityTests
{
    private static readonly TimeSpan LongPause = TimeSpan.FromMinutes(1);

    private readonly ChatActivity _activity = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_a_reply_being_written_nothing_waits()
    {
        Assert.True(_activity.IsIdle);
        Assert.True(await _activity.WaitUntilIdleAsync(LongPause, Ct));
    }

    [Fact]
    public async Task Waiting_ends_when_the_reply_is_finished()
    {
        var reply = _activity.BeginReply();
        var wait = _activity.WaitUntilIdleAsync(LongPause, Ct);
        Assert.False(_activity.IsIdle);
        Assert.False(wait.IsCompleted);

        reply.Dispose();

        Assert.True(await wait);
        Assert.True(_activity.IsIdle);
    }

    [Fact]
    public async Task With_two_replies_at_once_waiting_ends_after_both()
    {
        var first = _activity.BeginReply();
        var second = _activity.BeginReply();
        var wait = _activity.WaitUntilIdleAsync(LongPause, Ct);

        first.Dispose();
        Assert.False(_activity.IsIdle);
        Assert.False(wait.IsCompleted);

        second.Dispose();
        Assert.True(await wait);
    }

    [Fact]
    public void Finishing_the_same_reply_twice_does_not_finish_another()
    {
        var first = _activity.BeginReply();
        using var second = _activity.BeginReply();

        first.Dispose();
        first.Dispose();

        Assert.False(_activity.IsIdle);
    }

    [Fact]
    public async Task A_reply_after_a_quiet_moment_makes_others_wait_again()
    {
        _activity.BeginReply().Dispose();

        using var reply = _activity.BeginReply();

        Assert.False(_activity.IsIdle);
        Assert.False(await _activity.WaitUntilIdleAsync(TimeSpan.FromMilliseconds(20), Ct));
    }

    [Fact]
    public async Task Waiting_gives_up_after_the_longest_pause()
    {
        using var reply = _activity.BeginReply();

        Assert.False(await _activity.WaitUntilIdleAsync(TimeSpan.FromMilliseconds(20), Ct));
    }

    [Fact]
    public async Task Waiting_stops_when_cancelled()
    {
        using var reply = _activity.BeginReply();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var wait = _activity.WaitUntilIdleAsync(LongPause, cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
    }

    // --- Work that stops when a reply begins ---

    [Fact]
    public async Task Work_is_told_when_the_next_reply_begins()
    {
        var nextReply = _activity.NextReply;
        Assert.False(nextReply.IsCancellationRequested);
        var told = new TaskCompletionSource();
        await using var registration = nextReply.Register(told.SetResult);

        using var reply = _activity.BeginReply();

        await told.Task.WaitAsync(LongPause, Ct);
        Assert.True(nextReply.IsCancellationRequested);
    }

    [Fact]
    public void While_a_reply_is_being_written_work_is_told_at_once_and_afterwards_it_can_begin()
    {
        var reply = _activity.BeginReply();
        Assert.True(_activity.NextReply.IsCancellationRequested);

        reply.Dispose();

        Assert.False(_activity.NextReply.IsCancellationRequested);
    }
}
