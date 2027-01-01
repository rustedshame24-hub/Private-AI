using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Summaries;

namespace PrivateAI.API.Chat;

/// <summary>
/// In-memory plan of the conversations <see cref="ConversationSummaryWorker"/> summarises, and when. Losing it on a restart is
/// fine: the worker looks up every conversation that is not summarised when the API starts.
/// </summary>
internal sealed class SummarySchedule(ChatOptions options, TimeProvider timeProvider) : ISummaryScheduler
{
    /// <summary>It is planned just before the reply begins, and the work would only be interrupted by it.</summary>
    private static readonly TimeSpan ReplyBegins = TimeSpan.FromSeconds(1);

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, (UnsummarisedConversation Conversation, DateTimeOffset DueAt)> _planned = [];
    private TaskCompletionSource _changed = NewSignal();

    public void Schedule(UnsummarisedConversation conversation, bool isSoon)
    {
        ArgumentNullException.ThrowIfNull(conversation);

        var dueAt = isSoon ? timeProvider.GetUtcNow() + ReplyBegins : conversation.LastMessageAt + options.SummariseAfter;
        Change(() => _planned[conversation.Id] = (conversation, dueAt));
    }

    /// <summary>Plans a conversation again whose work did not finish, unless a message in it has planned it anew meanwhile.</summary>
    public void PutBack(UnsummarisedConversation conversation, TimeSpan after)
    {
        var dueAt = timeProvider.GetUtcNow() + after;
        Change(() => _planned.TryAdd(conversation.Id, (conversation, dueAt)));
    }

    /// <summary>
    /// Waits until a conversation is due, and takes it out of the plan. Of several, the one that became due last: somebody may be
    /// writing in it, while the old ones of a first start can wait.
    /// </summary>
    public async Task<UnsummarisedConversation> NextAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            Task changed;
            var wait = Timeout.InfiniteTimeSpan;
            lock (_gate)
            {
                var now = timeProvider.GetUtcNow();
                var due = _planned.Values.Where(planned => planned.DueAt <= now).ToList();
                if (due.Count > 0)
                {
                    var (conversation, _) = due.MaxBy(planned => planned.DueAt);
                    _planned.Remove(conversation.Id);
                    return conversation;
                }

                if (_planned.Count > 0)
                {
                    wait = _planned.Values.Min(planned => planned.DueAt) - now;
                }

                changed = _changed.Task;
            }

            try
            {
                await changed.WaitAsync(wait, timeProvider, cancellationToken);
            }
            catch (TimeoutException)
            {
                // The first one is due now.
            }
        }
    }

    private void Change(Action plan)
    {
        TaskCompletionSource changed;
        lock (_gate)
        {
            plan();
            changed = _changed;
            _changed = NewSignal();
        }

        changed.TrySetResult();
    }

    // The worker goes on on the thread pool, not inside Schedule on the chat request's thread.
    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
