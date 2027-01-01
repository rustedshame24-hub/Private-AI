using System.Diagnostics;
using Mediator;
using PrivateAI.API.Identity;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.ListUnsummarisedConversations;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Application.SummariseConversation;
using PrivateAI.Memory.Application.FindUnindexedConversations;
using PrivateAI.Memory.Application.IndexConversation;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Diagnostics;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.API.Chat;

/// <summary>
/// Summarises conversations in the background, one at a time and only while no reply is being written: both need the same model. When
/// a reply begins the work stops at once, and is done again later; the parts of a long conversation that were finished are kept. On
/// start it looks up what is not summarised, which the first time is every conversation there is. Each is summarised as the user
/// whose it is, and logged with an id of its own and without what it says.
/// Right after its summary a conversation is made findable by what it is about now, or is no longer found when it was deleted. An
/// index that is down is tried again later, and holds up no summary.
/// </summary>
internal sealed partial class ConversationSummaryWorker(
    SummarySchedule schedule,
    ChatActivity chatActivity,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<ConversationSummaryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestRetry = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(1);

    private enum Ending
    {
        Done,
        Interrupted,
        ModelFailed,
        IndexFailed,
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await PlanUnsummarisedAsync(stoppingToken);
        await Task.WhenAll(PlanUnindexedAsync(stoppingToken), WorkAsync(stoppingToken));
    }

    private async Task WorkAsync(CancellationToken stoppingToken)
    {
        var (retry, indexRetry) = (FirstRetry, FirstRetry);
        while (true)
        {
            var conversation = await schedule.NextAsync(stoppingToken);
            switch (await WorkOnAsync(conversation, stoppingToken))
            {
                case Ending.Done:
                    (retry, indexRetry) = (FirstRetry, FirstRetry);
                    break;
                case Ending.Interrupted:
                    schedule.PutBack(conversation, after: TimeSpan.Zero);
                    break;
                case Ending.ModelFailed:
                    // Every conversation needs the model, so none of the others is tried before it had time to come back.
                    schedule.PutBack(conversation, after: retry);
                    await Task.Delay(retry, timeProvider, stoppingToken);
                    retry = Longer(retry);
                    break;
                case Ending.IndexFailed:
                    // The summaries of the others do not need the index.
                    schedule.PutBack(conversation, after: indexRetry);
                    (retry, indexRetry) = (FirstRetry, Longer(indexRetry));
                    break;
                default:
                    throw new UnreachableException("Unhandled ending.");
            }
        }
    }

    private static TimeSpan Longer(TimeSpan retry) => retry * 2 < LongestRetry ? retry * 2 : LongestRetry;

    /// <summary>
    /// Plans what changed since it was indexed, which after an index was lost is every conversation there is. Tried until it
    /// works: Qdrant may start later than the API.
    /// </summary>
    private async Task PlanUnindexedAsync(CancellationToken stoppingToken)
    {
        for (var retry = FirstRetry; ; retry = Longer(retry))
        {
            using var trace = CurrentTrace.Begin("plan the index of conversations");
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var unindexed = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new FindUnindexedConversationsCommand(), stoppingToken);
                foreach (var conversation in unindexed)
                {
                    // One with new messages is planned already, and is indexed after its summary.
                    schedule.PutBack(new UnsummarisedConversation(conversation.Id, conversation.OwnerId, conversation.TenantId, DateTimeOffset.MinValue), after: TimeSpan.Zero);
                }

                if (unindexed.Count > 0)
                {
                    LogUnindexed(logger, unindexed.Count);
                }

                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogIndexPlanFailed(logger, exception.Message);
            }

            await Task.Delay(retry, timeProvider, stoppingToken);
        }
    }

    private async Task PlanUnsummarisedAsync(CancellationToken stoppingToken)
    {
        using var trace = CurrentTrace.Begin("plan summaries");
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var unsummarised = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ListUnsummarisedConversationsQuery(), stoppingToken);
            foreach (var conversation in unsummarised)
            {
                schedule.Schedule(conversation, isSoon: false);
            }

            if (unsummarised.Count > 0)
            {
                LogPlanned(logger, unsummarised.Count);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Usually the database is down. A conversation is planned again with its next message, or at the next start.
            LogPlanFailed(logger, exception);
        }
    }

    /// <summary>Runs the work on one conversation as its owner. A failure stays with that conversation.</summary>
    private async Task<Ending> WorkOnAsync(UnsummarisedConversation conversation, CancellationToken stoppingToken)
    {
        if (!await chatActivity.WaitUntilIdleAsync(LongestPause, stoppingToken))
        {
            return Ending.Interrupted;
        }

        using var trace = CurrentTrace.Begin("summarise and index conversation");
        using var work = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, chatActivity.NextReply);
        var timer = Stopwatch.StartNew();
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<RequestUser>().ActAs(conversation.OwnerId, conversation.TenantId);
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var outcome = await sender.Send(new SummariseConversationCommand(conversation.Id), work.Token);
            if (outcome is ConversationSummarised summarised)
            {
                LogSummarised(logger, conversation.Id, summarised.MessageCount, summarised.ModelRequests, timer.ElapsedMilliseconds);
            }
            else if (outcome is SummaryRefused refused)
            {
                LogRefused(logger, conversation.Id, string.Join(", ", refused.Problems));
            }

            var topics = await sender.Send(new IndexConversationCommand(conversation.Id), work.Token);
            LogIndexed(logger, conversation.Id, topics);
            return Ending.Done;
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            LogInterrupted(logger, conversation.Id, timer.ElapsedMilliseconds);
            return Ending.Interrupted;
        }
        catch (ChatModelException exception)
        {
            LogModelFailed(logger, conversation.Id, exception.Message);
            return Ending.ModelFailed;
        }
        catch (Exception exception) when (exception is EmbeddingModelException or SearchIndexException)
        {
            LogIndexFailed(logger, conversation.Id, exception.Message);
            return Ending.IndexFailed;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // E.g. the database went down. Its next message or the next start tries it again.
            LogCrashed(logger, exception, conversation.Id);
            return Ending.Done;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} conversations have messages that are not summarised")]
    private static partial void LogPlanned(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not look up which conversations to summarise; each is planned again with its next message")]
    private static partial void LogPlanFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Conversation {ConversationId} is summarised: {Messages} messages, {Requests} model requests in {ElapsedMs} ms")]
    private static partial void LogSummarised(ILogger logger, Guid conversationId, int messages, int requests, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Conversation {ConversationId} has no new summary, as what the model wrote could not be used twice: {Problems}")]
    private static partial void LogRefused(ILogger logger, Guid conversationId, string problems);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Summarising conversation {ConversationId} gave way to a reply after {ElapsedMs} ms")]
    private static partial void LogInterrupted(ILogger logger, Guid conversationId, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Conversation {ConversationId} could not be summarised and is tried again: {Reason}")]
    private static partial void LogModelFailed(ILogger logger, Guid conversationId, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} conversations changed since they were indexed, or never were")]
    private static partial void LogUnindexed(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not look up which conversations to index; it is tried again: {Reason}")]
    private static partial void LogIndexPlanFailed(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Conversation {ConversationId} can be found by {Topics} topics")]
    private static partial void LogIndexed(ILogger logger, Guid conversationId, int topics);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Conversation {ConversationId} could not be indexed and is tried again: {Reason}")]
    private static partial void LogIndexFailed(ILogger logger, Guid conversationId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Summarising conversation {ConversationId} crashed; it is tried again with its next message or at the next start")]
    private static partial void LogCrashed(ILogger logger, Exception exception, Guid conversationId);
}
