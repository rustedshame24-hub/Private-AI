using System.Diagnostics;
using Mediator;
using PrivateAI.API.Identity;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.ListUnsummarisedConversations;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Application.SummariseConversation;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Diagnostics;

namespace PrivateAI.API.Chat;

/// <summary>
/// Summarises conversations in the background, one at a time and only while no reply is being written: both need the same model. When
/// a reply begins the work stops at once, and is done again later; the parts of a long conversation that were finished are kept. On
/// start it looks up what is not summarised, which the first time is every conversation there is. Each is summarised as the user
/// whose it is, and logged with an id of its own and without what it says.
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
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await PlanUnsummarisedAsync(stoppingToken);
        var retry = FirstRetry;
        while (true)
        {
            var conversation = await schedule.NextAsync(stoppingToken);
            switch (await SummariseAsync(conversation, stoppingToken))
            {
                case Ending.Done:
                    retry = FirstRetry;
                    break;
                case Ending.Interrupted:
                    schedule.PutBack(conversation, after: TimeSpan.Zero);
                    break;
                case Ending.ModelFailed:
                    // Every conversation needs the model, so none of the others is tried before it had time to come back.
                    schedule.PutBack(conversation, after: retry);
                    await Task.Delay(retry, timeProvider, stoppingToken);
                    retry = retry * 2 < LongestRetry ? retry * 2 : LongestRetry;
                    break;
                default:
                    throw new UnreachableException("Unhandled ending.");
            }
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
    private async Task<Ending> SummariseAsync(UnsummarisedConversation conversation, CancellationToken stoppingToken)
    {
        if (!await chatActivity.WaitUntilIdleAsync(LongestPause, stoppingToken))
        {
            return Ending.Interrupted;
        }

        using var trace = CurrentTrace.Begin("summarise conversation");
        using var work = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, chatActivity.NextReply);
        var timer = Stopwatch.StartNew();
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<RequestUser>().ActAs(conversation.OwnerId, conversation.TenantId);
            var outcome = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SummariseConversationCommand(conversation.Id), work.Token);
            if (outcome is ConversationSummarised summarised)
            {
                LogSummarised(logger, conversation.Id, summarised.MessageCount, summarised.ModelRequests, timer.ElapsedMilliseconds);
            }
            else if (outcome is SummaryRefused refused)
            {
                LogRefused(logger, conversation.Id, string.Join(", ", refused.Problems));
            }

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

    [LoggerMessage(Level = LogLevel.Error, Message = "Summarising conversation {ConversationId} crashed; it is tried again with its next message or at the next start")]
    private static partial void LogCrashed(ILogger logger, Exception exception, Guid conversationId);
}
