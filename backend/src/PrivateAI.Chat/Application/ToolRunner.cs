using System.Text.RegularExpressions;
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
    /// <summary>The names of the arguments it ran with; "(other)" for one the model made up that does not look like a name.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>The names of the arguments that were left out because the question does not mention them.</summary>
    public IReadOnlyList<string> LeftOut { get; init; } = [];

    /// <summary>How many records it found.</summary>
    public int RecordCount { get; init; }

    public ToolRunDetails Details { get; init; } = ToolRunDetails.None;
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
public sealed partial class ToolRunner(IEnumerable<IToolRunLog> logs, TimeProvider timeProvider)
{
    private const string OtherName = "(other)";

    /// <inheritdoc cref="IChatToolbox.RunAsync"/>
    public Task<ChatToolResult> RunAsync(
        SourceId source, IChatToolbox toolbox, ChatToolCall toolCall, AskedQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toolbox);
        ArgumentNullException.ThrowIfNull(toolCall);
        return CheckedAsync(source, toolbox, toolCall, () => toolbox.RunAsync(toolCall, question, cancellationToken));
    }

    /// <inheritdoc cref="IChatToolbox.RunAgainAsync"/>
    public Task<ChatToolResult> RunAgainAsync(
        SourceId source, IChatToolbox toolbox, ChatToolCall toolCall, DateOnly askedOn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toolbox);
        ArgumentNullException.ThrowIfNull(toolCall);
        return CheckedAsync(source, toolbox, toolCall, () => toolbox.RunAgainAsync(toolCall, askedOn, cancellationToken));
    }

    private async Task<ChatToolResult> CheckedAsync(SourceId source, IChatToolbox toolbox, ChatToolCall toolCall, Func<Task<ChatToolResult>> run)
    {
        var tool = toolbox.Catalog.FirstOrDefault(known => known.Tool.Name == toolCall.Name);
        if (tool is { NeedsApproval: true })
        {
            Write(new ToolRun(source, tool, TimeSpan.Zero, ToolRunOutcome.Refused));
            return new ChatToolResult(
                $"{toolCall.Name} was not run: it changes data, and this application only reads data. Tell the user so.", Succeeded: false, RecordCount: 0);
        }

        var started = timeProvider.GetTimestamp();
        var outcome = ToolRunOutcome.Stopped;
        ChatToolResult? result = null;
        try
        {
            // A name that is not in the catalogue still goes to the toolbox: it runs nothing and says which tools there are.
            result = await run();
            outcome = tool is null ? ToolRunOutcome.UnknownTool : result.Succeeded ? ToolRunOutcome.Succeeded : ToolRunOutcome.Failed;
            return result;
        }
        finally
        {
            Write(Described(new ToolRun(source, tool, timeProvider.GetElapsedTime(started), outcome), toolCall, result));
        }
    }

    /// <summary>The run with what the result says about it, and no name the model may have put a value in.</summary>
    private static ToolRun Described(ToolRun run, ChatToolCall toolCall, ChatToolResult? result)
    {
        var known = run.Tool?.Tool.Parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal) ?? [];

        // A name that is not in the model's call was put there by the code or the connector file.
        string Safe(string name) => known.Contains(name) || !toolCall.Arguments.ContainsKey(name) || FieldName().IsMatch(name) ? name : OtherName;

        var details = result?.Details ?? ToolRunDetails.None;
        return run with
        {
            Arguments = [.. (result?.Arguments ?? toolCall.Arguments).Keys.Select(Safe)],
            LeftOut = [.. (result?.LeftOut ?? []).Select(Safe)],
            RecordCount = result?.RecordCount ?? 0,
            Details = details with
            {
                Decisions = [.. details.Decisions.Select(decision => decision.Name is { } name ? decision with { Name = Safe(name) } : decision)],
            },
        };
    }

    /// <summary>How a field is named: "tanggal_masuk". Not "Siti", "siti aminah" or "K-002".</summary>
    [GeneratedRegex("^[a-z][a-z_]{0,29}$")]
    private static partial Regex FieldName();

    private void Write(ToolRun run)
    {
        foreach (var log in logs)
        {
            log.Write(run);
        }
    }
}
