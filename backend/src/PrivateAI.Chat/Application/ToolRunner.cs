using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

/// <summary>How a tool call ended.</summary>
public enum ToolRunOutcome
{
    Succeeded,

    /// <summary>The arguments were wrong or the data could not be fetched; the model was told why.</summary>
    Failed,

    /// <summary>The model named a tool that is not in the catalogue.</summary>
    UnknownTool,

    /// <summary>The tool changes data, so it was not run.</summary>
    Refused,

    /// <summary>The request was cancelled, or an unexpected error ended it.</summary>
    Stopped,
}

/// <summary>One tool call, for the log. It has no arguments and no result: those hold personal data.</summary>
/// <param name="Tool">The tool in the catalogue; <c>null</c> for a name the model made up, which may hold anything.</param>
public sealed record ToolRun(SourceId Source, CatalogTool? Tool, TimeSpan Duration, ToolRunOutcome Outcome)
{
    /// <summary>The names of the arguments that were left out because the question does not mention them.</summary>
    public IReadOnlyList<string> LeftOut { get; init; } = [];
}

/// <summary>Where every tool call is written down.</summary>
public interface IToolRunLog
{
    void Write(ToolRun run);
}

/// <summary>
/// Runs every tool call of every answer source, so checking a tool and logging its use is in one place (ADR-0025).
/// Only tools that read data run.
/// </summary>
public sealed class ToolRunner(IToolRunLog log, TimeProvider timeProvider)
{
    /// <inheritdoc cref="IChatToolbox.RunAsync"/>
    public async Task<ChatToolResult> RunAsync(
        SourceId source, IChatToolbox toolbox, ChatToolCall toolCall, AskedQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toolbox);
        ArgumentNullException.ThrowIfNull(toolCall);

        var tool = toolbox.Catalog.FirstOrDefault(known => known.Tool.Name == toolCall.Name);
        if (tool is { NeedsApproval: true })
        {
            log.Write(new ToolRun(source, tool, TimeSpan.Zero, ToolRunOutcome.Refused));
            return new ChatToolResult(
                $"{toolCall.Name} was not run: it changes data, and this application only reads data. Tell the user so.", Succeeded: false, RecordCount: 0);
        }

        var started = timeProvider.GetTimestamp();
        var outcome = ToolRunOutcome.Stopped;
        IReadOnlyList<string> leftOut = [];
        try
        {
            // A name that is not in the catalogue still goes to the toolbox: it runs nothing and says which tools there are.
            var result = await toolbox.RunAsync(toolCall, question, cancellationToken);
            outcome = tool is null ? ToolRunOutcome.UnknownTool : result.Succeeded ? ToolRunOutcome.Succeeded : ToolRunOutcome.Failed;
            leftOut = result.LeftOut;
            return result;
        }
        finally
        {
            log.Write(new ToolRun(source, tool, timeProvider.GetElapsedTime(started), outcome) { LeftOut = leftOut });
        }
    }
}
