namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// Knows whether a chat reply is being written right now, so background work can give way to it.
/// Document indexing runs the embedding model on the CPU, and the chat model also needs the CPU for the
/// layers that do not fit in GPU memory: measured, a reply drops from about 18 to 1 token per second while
/// a document is indexed. Indexing therefore waits between batches while any reply is being written.
/// </summary>
/// <remarks>One instance for the whole API (singleton); safe to use from many requests at once.</remarks>
public sealed class ChatActivity
{
    private readonly Lock _gate = new();
    private int _replies;
    private TaskCompletionSource _idle = NewIdleSignal(completed: true);

    /// <summary>True when no reply is being written.</summary>
    public bool IsIdle
    {
        get
        {
            lock (_gate)
            {
                return _replies == 0;
            }
        }
    }

    /// <summary>Marks a reply as being written until the returned object is disposed.</summary>
    public IDisposable BeginReply()
    {
        lock (_gate)
        {
            if (_replies++ == 0)
            {
                _idle = NewIdleSignal(completed: false);
            }
        }

        return new Reply(this);
    }

    /// <summary>
    /// Completes when no reply is being written, or after <paramref name="maxPause"/> at the latest, so a
    /// steady stream of chats (or a reply that was never marked finished) cannot stop indexing for good.
    /// </summary>
    /// <returns>True when the chat went quiet; false when the wait gave up after <paramref name="maxPause"/>.</returns>
    public async Task<bool> WaitUntilIdleAsync(TimeSpan maxPause, CancellationToken cancellationToken)
    {
        Task idle;
        lock (_gate)
        {
            idle = _idle.Task;
        }

        try
        {
            await idle.WaitAsync(maxPause, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private void EndReply()
    {
        TaskCompletionSource? nowIdle = null;
        lock (_gate)
        {
            if (--_replies == 0)
            {
                nowIdle = _idle;
            }
        }

        nowIdle?.TrySetResult();
    }

    // Waiters continue on the thread pool, not inside EndReply on the chat request's thread.
    private static TaskCompletionSource NewIdleSignal(bool completed)
    {
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (completed)
        {
            signal.SetResult();
        }

        return signal;
    }

    private sealed class Reply(ChatActivity owner) : IDisposable
    {
        private int _finished;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _finished, 1) == 0)
            {
                owner.EndReply();
            }
        }
    }
}
