using Mediator;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application.GetLatestTables;

/// <summary>
/// Use case "the user wants to see the rows of an earlier reply". Only the owner of a conversation can load it, and the tools run through
/// <see cref="ToolRunner"/>, so only those that read data run and each run is logged. The rows are given to the user and kept nowhere.
/// </summary>
public sealed class GetLatestTablesHandler(
    IConversationReadOnlyRepository conversations, AnswerSources sources, ToolRunner toolRunner, TimeProvider clock) : IQueryHandler<GetLatestTablesQuery, LatestTables?>
{
    public async ValueTask<LatestTables?> Handle(GetLatestTablesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var conversation = await conversations.GetAsync(query.ConversationId, cancellationToken);
        if (conversation?.Messages.FirstOrDefault(message => message.Id == query.MessageId) is not { } reply)
        {
            return null;
        }

        var askedOn = reply.DayIn(clock.LocalTimeZone);
        var lookups = (reply.ToolCalls ?? [])
            .Select((toolCall, index) => (Index: index, Shown: sources.Show(reply.AnswerSource, toolCall, askedOn)))
            .Where(lookup => lookup.Shown.CanFetchRows)
            .ToList();
        var tables = new List<LatestTable>();
        if (lookups.Count > 0)
        {
            var (toolbox, problem) = await ToolboxAsync(reply.AnswerSource, query.ConversationId, cancellationToken);
            foreach (var (index, shown) in lookups)
            {
                tables.Add(toolbox is null
                    ? new LatestTable(index, null, problem)
                    : await RunAgainAsync(reply.AnswerSource!, toolbox, index, shown.ToolCall, askedOn, cancellationToken));
            }
        }

        return new LatestTables(clock.GetUtcNow(), tables);
    }

    private async Task<LatestTable> RunAgainAsync(
        SourceId source, IChatToolbox toolbox, int index, MessageToolCall toolCall, DateOnly askedOn, CancellationToken cancellationToken)
    {
        if (toolbox.Catalog.All(known => known.Tool.Name != toolCall.Name))
        {
            return new LatestTable(index, null, LatestTableProblem.ToolGone);
        }

        var result = await toolRunner.RunAgainAsync(source, toolbox, new ChatToolCall(toolCall.Name, toolCall.Arguments), askedOn, cancellationToken);
        return !result.Succeeded ? new LatestTable(index, null, LatestTableProblem.Unavailable)
            : result.Table is not { Rows.Count: > 0 } table ? new LatestTable(index, null, LatestTableProblem.NothingFound, result.Details.DataAsOf)
            : new LatestTable(index, table, DataAsOf: result.Details.DataAsOf);
    }

    /// <summary>The tools of the source as they are now, or why there are none.</summary>
    private async Task<(IChatToolbox? Toolbox, LatestTableProblem? Problem)> ToolboxAsync(SourceId? id, Guid conversationId, CancellationToken cancellationToken)
    {
        if (sources.Find(id) is not { } source)
        {
            return (null, LatestTableProblem.SourceOff);
        }

        // There is no message to prepare an answer to, only tools to get.
        var nothingAsked = new SourceQuestion(
            string.Empty, Hint: null, await sources.OfferedAsync(cancellationToken), GoesOnFrom: null, conversationId, TokenBudget: 0, IsTried: true);
        return await source.PrepareAsync(nothingAsked, cancellationToken) is ToolAnswer { Toolbox: var toolbox } ? (toolbox, null) : (null, LatestTableProblem.Unavailable);
    }
}
