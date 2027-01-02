using System.Globalization;
using System.Text.Json;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Questions;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors;

/// <summary>A remote tool that passed every check, how the model fills it in, and what the connector file says about it.</summary>
public sealed record ActiveTool(RemoteTool Tool, IReadOnlyList<ConnectorParameter> Parameters, ConnectorToolSettings Settings);

/// <summary>
/// The tools of one connector, offered to the model as the remote system defines them. Nothing here knows which
/// system it is: the label, the instructions and the tools all come from the connector file and the system itself.
/// </summary>
/// <remarks>
/// What a remote system returns is data from outside this application, so the answer round puts it in an
/// <c>&lt;external_data&gt;</c> block the system cannot close, and tells the model it is data, not instructions.
/// A tool the connector file maps to a chart gets one more argument, <see cref="ChartArgument"/>: the model only asks
/// for a chart, and code draws it from the system's rows (<see cref="ConnectorChart"/>).
/// An argument the file has words for, or that is a date of a period, is filled in with the user's own words, and
/// <see cref="ArgumentCheck"/> turns them into the system's values (ADR-0027).
/// </remarks>
public sealed class ConnectorToolbox(
    McpConnectorDefinition definition, IReadOnlyList<ActiveTool> tools, IRemoteToolCaller system) : IChatToolbox
{
    /// <summary>The argument with which the model asks for a chart; never sent to the remote system.</summary>
    public const string ChartArgument = "chart";

    /// <summary>The argument with which the model names a period, in the user's words; the remote system gets its two dates.</summary>
    public const string PeriodArgument = "period";

    private const string DataTag = "external_data";
    private const string RowsProperty = "rows";

    /// <summary>Said with a result that was cut; not when the user sees the rest in a table.</summary>
    internal const string NarrowIt = " Tell the user to narrow the question, for example to a shorter period.";

    private const string NoChartOfThis = "No chart was drawn: this data cannot be shown as a chart. Tell the user so, and answer from the data.";

    private static readonly ChatToolParameter ChartParameter = new(
        ChartArgument, "Only when the user asks for a chart (grafik, diagram): pie or bar. Leave it out otherwise.", Required: false);

    private readonly IReadOnlyList<(string Word, QuestionText Words)> _notAvailable =
        [.. definition.NotAvailable.Select(word => (word, new QuestionText(word)))];

    // A list several tools use is one list.
    private readonly IReadOnlyList<ConnectorWordList> _wordLists = [.. tools.SelectMany(tool => tool.Settings.Words.Values).Distinct()];

    public IReadOnlyList<ChatTool> Tools { get; } = [.. tools.Select(Offered)];

    // The registry never activates a tool the vendor marks as changing data; the mark is kept, so one that got here
    // anyway would still not run.
    public IReadOnlyList<CatalogTool> Catalog { get; } =
        [.. tools.Select(tool => new CatalogTool(Offered(tool), tool.Tool.MarkedEffect ?? ToolEffect.ReadsData, ToolDefinitionHash.Compute(tool.Tool)))];

    /// <summary>The tool definitions go with the first round, and up to the largest result with the second.</summary>
    public int ReservedTokens =>
        TokenEstimate.Of(string.Concat(Tools.Select(Describe)))
        + TokenEstimate.Of(new string(' ', definition.MaxResultCharacters));

    public string Instructions(DateOnly today)
    {
        var translates = tools.Any(tool => tool.Settings.Words.Count > 0 || tool.Settings.Period is not null);
        (string, string)[] day = [("today", Day(today)), ("weekday", today.DayOfWeek.ToString())];
        var instructions = ConnectorPrompts.Any.Write(
            "choose a tool",
            ("label", definition.Source.Label),
            ("description", definition.Source.Description),
            ("chart", ChartArgument),
            ("arguments", translates
                ? ConnectorPrompts.Any.Write("arguments in the user's words", day)
                : ConnectorPrompts.Any.Write("arguments in the system's values", [.. day, ("periods", Periods(today))])));
        return definition.Instructions.Length > 0 ? $"{instructions}\n{definition.Instructions}" : instructions;
    }

    public string AnswerInstructions(DateOnly today, IReadOnlyList<ChatToolResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        return ConnectorPrompts.Any.Write(
            "answer",
            ("label", definition.Source.Label),
            ("tag", DataTag),
            ("data", string.Join("\n\n", results.Select(result => Sealed(ShownTable.Content(result))))),
            ("table", ShownTable.Rule(results) is { } rule ? $"\n{rule}" : string.Empty),
            ("chart", results.Any(result => result.Chart is not null) ? $"\n{ConnectorPrompts.Any["chart"]}" : string.Empty));
    }

    /// <summary>A connected system has no tool that says what can be asked; the model answers from the tools' descriptions.</summary>
    public ChatToolCall? HelpCall(string message) => null;

    /// <summary>
    /// What the file says the system knows tells the model what the chat is about. The rules and examples are the chat's
    /// own, for any data: a connector file has none.
    /// </summary>
    public FollowUpGuide FollowUp { get; } = new(
        $"{definition.Source.Label} ({definition.Source.Description.Trim().TrimEnd('.')})", definition.Source.Label);

    /// <summary>
    /// What any rewrite must keep, and the values of the file's word lists the user named: "yang prioritas tinggi aja" keeps
    /// its priority, and "yang belum selesai" stays denied.
    /// </summary>
    public IReadOnlyList<RewriteProblem> RewriteProblems(FollowUpRewrite rewrite)
    {
        ArgumentNullException.ThrowIfNull(rewrite);

        var message = new QuestionText(rewrite.Message);
        var rewritten = new QuestionText(rewrite.Rewritten);
        return
        [
            .. FollowUpCheck.Problems(rewrite, past: true)
                .Concat(_wordLists.Select(list => LostValue(list, message, rewritten)).OfType<RewriteProblem>())
                .Distinct(),
        ];
    }

    public async Task<ChatToolResult> RunAsync(ChatToolCall toolCall, AskedQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        ArgumentNullException.ThrowIfNull(question);

        var run = new RunNotes();
        return run.AddedTo(await RunAsync(toolCall, question, run, cancellationToken));
    }

    public async Task<ChatToolResult> RunAgainAsync(ChatToolCall toolCall, DateOnly askedOn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toolCall);

        // A system is asked with dates, never with "this month", so the day it was asked on does not matter.
        var run = new RunNotes();
        return Find(toolCall.Name) is { } tool ? run.AddedTo(await AskAsync(tool, toolCall, run, cancellationToken)) : Unknown(toolCall);
    }

    private ActiveTool? Find(string name) => tools.FirstOrDefault(candidate => candidate.Tool.Name == name);

    private ChatToolResult Unknown(ChatToolCall toolCall) =>
        Failed(toolCall, $"There is no tool '{toolCall.Name}'. The tools are: {string.Join(", ", Tools.Select(offered => offered.Name))}.");

    private async Task<ChatToolResult> RunAsync(ChatToolCall toolCall, AskedQuestion question, RunNotes run, CancellationToken cancellationToken)
    {
        // Before anything else: the model picks some tool for it, and takes what that tool returns for the answer.
        if (NotAvailableIn(question.Text) is { Count: > 0 } missing)
        {
            run.Decided(ToolDecisionCode.DataNotKept);
            return Failed(
                toolCall,
                $"The {definition.Source.Label} system has no data about {string.Join(", ", missing.Select(word => $"'{word}'"))}. " +
                "Nothing was looked up. Tell the user this in the language of their message; do not guess.");
        }

        if (Find(toolCall.Name) is not { } tool)
        {
            return Unknown(toolCall);
        }

        var check = ArgumentCheck.Check(tool, toolCall.Arguments, question, run);
        if (check.Refusal is { } refusal)
        {
            return Failed(toolCall, refusal);
        }

        var asked = toolCall with { Arguments = check.Arguments };
        var result = await AskAsync(tool, asked, run, cancellationToken);
        return result with { Arguments = asked.Arguments, LeftOut = check.LeftOut };
    }

    /// <summary>The words of the message one list explains, when the rewrite no longer names or denies the same values.</summary>
    private static RewriteProblem? LostValue(ConnectorWordList list, QuestionText message, QuestionText rewritten)
    {
        var said = WordMentions.Find(list, message);
        if (said.Values.Count == 0)
        {
            return null;
        }

        var kept = WordMentions.Find(list, rewritten);
        return said.Values.All(kept.Values.Contains) && said.Denied.All(kept.Denied.Contains)
            ? null
            : FollowUpCheck.Lost(string.Join(' ', said.Covered.Order().Select(index => message[index])));
    }

    /// <summary>
    /// What the question names that the system does not keep, as whole words: "biasa" is one letter from "biaya", so a
    /// typing mistake is not read as one of them.
    /// </summary>
    private List<string> NotAvailableIn(string question)
    {
        if (_notAvailable.Count == 0)
        {
            return [];
        }

        var text = new QuestionText(question);
        return [.. _notAvailable.Where(entry => text.Holds(entry.Words)).Select(entry => entry.Word)];
    }

    /// <summary>Asks the remote system, with the arguments as it knows them.</summary>
    private async Task<ChatToolResult> AskAsync(ActiveTool tool, ChatToolCall toolCall, RunNotes run, CancellationToken cancellationToken)
    {
        var (given, chartKind) = SplitChart(tool, toolCall.Arguments);
        var (arguments, problem) = ToolParameters.Convert(tool.Parameters, given);
        if (arguments is null)
        {
            run.Decided(ToolDecisionCode.UnreadableValue);
            return Failed(toolCall, problem!);
        }

        RemoteToolResult result;
        try
        {
            result = await system.CallAsync(tool.Tool.Name, arguments, cancellationToken);
        }
        catch (RemoteToolServerException)
        {
            // Why it failed is logged where it happened; the model only learns that nothing was looked up.
            run.Decided(ToolDecisionCode.SystemUnavailable);
            return Failed(toolCall, $"The {definition.Source.Label} system could not be reached. Nothing was looked up.");
        }

        if (result.IsError)
        {
            return Failed(toolCall, Cut(result.Text));
        }

        var (chart, chartNote) = chartKind is null ? (null, null)
            : tool.Settings.Chart is { } mapping ? ConnectorChart.Build(mapping, chartKind, result.Structured, NameOfGroup(tool, given), IsOverTime(tool, given))
            : (null, NoChartOfThis);
        if (chartKind is not null && chart is null)
        {
            run.Decided(ToolDecisionCode.ChartNotDrawn);
        }

        var content = $"{Call(toolCall)} returned:\n{Cut(result.Text)}";
        return new ChatToolResult(
            chartNote is null ? content : $"{content}\n{chartNote}", Succeeded: true, RecordCount(result.Structured), chart)
        {
            KeyNumber = chart is null && IsOneNumber(tool, given) ? ConnectorChart.OnlyNumber(tool.Settings.Chart!, result.Structured) : null,
            Table = ConnectorTable.Of(tool.Settings, result.Structured, tool.Settings.Chart?.By is { } by ? given.GetValueOrDefault(by) : null),
        };
    }

    /// <summary>What the rows of a chart are per, as the user calls it.</summary>
    private static string? NameOfGroup(ActiveTool tool, IReadOnlyDictionary<string, string> given) =>
        tool.Settings.Chart?.By is { } by && given.TryGetValue(by, out var group) ? tool.Settings.Words[by].NameOf(group) : null;

    private static bool IsOverTime(ActiveTool tool, IReadOnlyDictionary<string, string> given) =>
        tool.Settings.Chart is { By: { } by, Time: var time } && given.TryGetValue(by, out var group) && time.Contains(group, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether one row of the tool is one number the user knows the meaning of: of everything, or of a moment in time.</summary>
    private static bool IsOneNumber(ActiveTool tool, IReadOnlyDictionary<string, string> given) =>
        tool.Settings.Chart is { } mapping && (mapping.By is null || IsOverTime(tool, given));

    private static ChatTool Offered(ActiveTool tool) =>
        new(
            tool.Tool.Name,
            tool.Tool.Description,
            [.. tool.Parameters.Select(parameter => OfferedParameter(tool, parameter)).OfType<ChatToolParameter>(), .. tool.Settings.Chart is null ? [] : (ChatToolParameter[])[ChartParameter]]);

    /// <summary>
    /// The parameter as the model fills it in. The vendor's own description is not used for one that is translated: it names
    /// the vendor's values, and the model then writes one of those instead of what the user said.
    /// </summary>
    private static ChatToolParameter? OfferedParameter(ActiveTool tool, ConnectorParameter parameter)
    {
        if (tool.Settings.Words.TryGetValue(parameter.Name, out var list))
        {
            return new ChatToolParameter(parameter.Name, InTheUsersWords($"The {list.Label}", parameter.Required), parameter.Required);
        }

        return tool.Settings.Period switch
        {
            { } period when parameter.Name == period.From => new ChatToolParameter(PeriodArgument, InTheUsersWords("The period", parameter.Required), parameter.Required),
            { } period when parameter.Name == period.To => null, // One period stands for both dates.
            _ => ToolParameters.ToChatParameter(parameter),
        };
    }

    private static string InTheUsersWords(string what, bool required) =>
        $"{what}, copied from the message in the user's own words.{(required ? string.Empty : " Leave it out when the message does not say it.")}";

    /// <summary>
    /// The arguments for the remote system, and the chart the model asked for (null when none). Also for a tool without a chart:
    /// measured with llama3.1:8b, "bikin bar chart-nya" after a list was then refused for that argument, and the user was told
    /// that there is no data (2 of 3).
    /// </summary>
    private static (IReadOnlyDictionary<string, string> Given, string? ChartKind) SplitChart(
        ActiveTool tool, IReadOnlyDictionary<string, string> arguments)
    {
        if (HasOwnChartArgument(tool) || !arguments.TryGetValue(ChartArgument, out var kind))
        {
            return (arguments, null);
        }

        var given = arguments.Where(argument => argument.Key != ChartArgument).ToDictionary(StringComparer.Ordinal);
        return (given, ToolParameters.IsNothing(kind) ? null : kind);
    }

    /// <summary>Whether "chart" is something the remote system itself asks for.</summary>
    internal static bool HasOwnChartArgument(ActiveTool tool) => tool.Parameters.Any(parameter => parameter.Name == ChartArgument);

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// The periods people name, in their words, worked out from today (a week runs Monday to Sunday): a small model gets
    /// "bulan ini" and "minggu depan" wrong when it has to count the days itself (measured: "bulan ini" became
    /// 2024-01-01). No "this year": offered, it became the period of questions that named none (measured, 3 of 25).
    /// </summary>
    private static string Periods(DateOnly today)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var firstOfMonth = new DateOnly(today.Year, today.Month, 1);
        return ConnectorPrompts.Any.Write(
            "periods",
            [
                .. Dates("thisWeek", monday, monday.AddDays(6)),
                .. Dates("lastWeek", monday.AddDays(-7), monday.AddDays(-1)),
                .. Dates("nextWeek", monday.AddDays(7), monday.AddDays(13)),
                .. Dates("thisMonth", firstOfMonth, firstOfMonth.AddMonths(1).AddDays(-1)),
                .. Dates("lastMonth", firstOfMonth.AddMonths(-1), firstOfMonth.AddDays(-1)),
                .. Dates("nextMonth", firstOfMonth.AddMonths(1), firstOfMonth.AddMonths(2).AddDays(-1)),
            ]);

        static (string, string)[] Dates(string period, DateOnly first, DateOnly last) =>
            [($"{period}.first", Day(first)), ($"{period}.last", Day(last))];
    }

    private static string Describe(ChatTool tool) =>
        tool.Name + tool.Description + string.Concat(tool.Parameters.Select(parameter => parameter.Name + parameter.Description));

    private static ChatToolResult Failed(ChatToolCall toolCall, string reason) =>
        new($"{Call(toolCall)} failed: {reason}", Succeeded: false, RecordCount: 0);

    private static string Call(ChatToolCall toolCall) =>
        $"{toolCall.Name}({string.Join(", ", toolCall.Arguments.Select(argument => $"{argument.Key}={argument.Value}"))})";

    private string Cut(string text) =>
        text.Length <= definition.MaxResultCharacters
            ? text
            : $"{text[..definition.MaxResultCharacters]}\n[The result was cut here because it is too long.{NarrowIt}]";

    // The data block ends where this application ends it, whatever the remote system wrote.
    private static string Sealed(string content) =>
        content.Replace($"</{DataTag}", $"</{DataTag}_", StringComparison.OrdinalIgnoreCase);

    /// <summary>How many records came back, for the user to see: the rows of a list, or one for a single record.</summary>
    private static int RecordCount(JsonElement? structured) => structured switch
    {
        { ValueKind: JsonValueKind.Object } data when data.TryGetProperty(RowsProperty, out var rows) && rows.ValueKind == JsonValueKind.Array =>
            rows.GetArrayLength(),
        { ValueKind: JsonValueKind.Object } => 1,
        _ => 0,
    };
}
