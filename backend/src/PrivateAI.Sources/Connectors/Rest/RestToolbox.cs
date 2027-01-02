using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// The tools of one system with a REST API: which rows match, how many there are per group, and what can be asked. Their
/// names, descriptions and every text for the model come from the connector file; the answers are worked out here from
/// the day's rows, so the model never filters, counts or calculates.
/// </summary>
/// <param name="offered">The sources that can be asked now, for the lines that are only said with or without another one.</param>
internal sealed class RestToolbox(
    RestConnectorDefinition definition, RestConnection system, IReadOnlyCollection<SourceId> offered, TimeProvider clock) : IChatToolbox
{
    // Room for the notes and headings around the rows.
    private const int TokensForNotes = 300;

    private readonly RestQueries _queries = new(definition, system, clock);

    private readonly string _help = string.Join('\n', [definition.Tools.Help.Text, .. Said(definition.Tools.Help.Lines, offered, bullet: string.Empty)]);

    public IReadOnlyList<ChatTool> Tools { get; } = ToolsOf(definition);

    public IReadOnlyList<CatalogTool> Catalog => QueryTools.Catalog(Tools);

    public int ReservedTokens =>
        QueryTools.DefinitionTokens(Tools)
        + definition.Catalog.Limits.Rows * definition.Catalog.Limits.TokensPerRow
        + TokensForNotes
        + QueryTools.ResultFrameTokens;

    public FollowUpGuide FollowUp { get; } = new(definition.Texts.FollowUp.About, definition.Texts.FollowUp.Topic)
    {
        Rules = definition.Texts.FollowUp.Rules,
        Examples = definition.Texts.FollowUp.Examples,
    };

    /// <summary>The tools as the model is offered them; only a period is required.</summary>
    public static IReadOnlyList<ChatTool> ToolsOf(RestConnectorDefinition definition)
    {
        var (list, count, help) = definition.Tools;
        IReadOnlyList<ChatToolParameter> period = definition.Catalog.Period is { } asked ? RestPeriodArguments.Parameters(asked) : [];
        List<ChatToolParameter> fields =
            [.. definition.Catalog.Fields.Where(field => field.Description is not null).Select(field => Optional(field.Name, field.Description!))];
        return
        [
            new(list.Name, list.Description, [.. period, .. fields, .. Arguments(list)]),
            new(count.Name, count.Description, [.. period, .. Arguments(count), .. fields]),
            new(help.Name, help.Description, []),
        ];

        static IEnumerable<ChatToolParameter> Arguments(RestTool tool) => tool.Arguments.Select(argument => Optional(argument.Key, argument.Value));

        static ChatToolParameter Optional(string name, string description) => new(name, description, Required: false);
    }

    public ChatToolCall? HelpCall(string message) => QueryTools.HelpCall(definition.Tools.Help.Name, message);

    public IReadOnlyList<RewriteProblem> RewriteProblems(FollowUpRewrite rewrite) => RestFollowUpCheck.Problems(definition, rewrite);

    public string Instructions(DateOnly today) =>
        definition.Texts.Instructions.Write(name => RestDates.Write(name, today));

    /// <summary>The system's answers in a block with the file's tag, with how to answer from them.</summary>
    public string AnswerInstructions(DateOnly today, IReadOnlyList<ChatToolResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        if (definition.Tools.Help.Answer is { } aboutHelp && results.Count > 0 && results.All(result => result.Content == _help))
        {
            return HelpInstructions(aboutHelp);
        }

        var answer = definition.Texts.Answer;
        // What the file says about naming every row or group is for an answer without a table, which has them all.
        IReadOnlyList<ChatToolResult> onlyTold = [.. results.Where(result => result.Table is null)];
        List<string> rules = [.. Said(answer.Rules.Where(rule => Applies(rule.When, rule.When == RestLineCondition.ChartSplit ? results : onlyTold)), offered)];
        if (Says(results, RestQueries.DataAsOf))
        {
            rules.Add(ConnectorPrompts.Rest.Write("data as of an earlier day", ("system", _queries.Catalog.Source)));
        }

        if (Says(results, RestQueries.DataThrough))
        {
            rules.Add(ConnectorPrompts.Rest.Write("data through a day", ("subject", definition.Catalog.Subject)));
        }

        if (ShownTable.Rule(results) is { } tableRule)
        {
            rules.Add(tableRule);
        }

        if (QueryTools.ChartRule(results, answer.ChartCounts ?? definition.Catalog.Items) is { } chartRule)
        {
            rules.Add($"- {chartRule}");
        }

        return ConnectorPrompts.Rest.Write(
            "answer",
            ("today", RestFields.Written(today)),
            ("weekday", today.DayOfWeek.ToString()),
            ("asked", answer.Asked),
            ("tag", answer.Tag),
            ("rules", OnLines(rules)),
            ("data", string.Join("\n\n", results.Select(result => Sealed(ShownTable.Content(result).Trim())))));
    }

    /// <summary>What can be asked, told as that and not as data: a model otherwise answers with data that is not there (measured).</summary>
    private string HelpInstructions(RestHelpAnswer answer) => ConnectorPrompts.Rest.Write(
        "help",
        ("asked", answer.Asked),
        ("tag", answer.Tag),
        ("subject", definition.Catalog.Subject),
        ("rules", OnLines(Said(answer.Rules, offered))),
        ("help", _help));

    /// <summary>Each on a line of its own after what stands before them; nothing when there are none.</summary>
    private static string OnLines(IEnumerable<string> rules) => string.Concat(rules.Select(rule => $"\n{rule}"));

    public async Task<ChatToolResult> RunAsync(ChatToolCall toolCall, AskedQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        ArgumentNullException.ThrowIfNull(question);

        var (list, count, help) = definition.Tools;
        if (toolCall.Name == help.Name)
        {
            // Nothing to look up, so any arguments the model made up do not matter.
            return new ChatToolResult(_help, Succeeded: true, RecordCount: 0);
        }

        if (toolCall.Name != list.Name && toolCall.Name != count.Name)
        {
            return Unknown(toolCall);
        }

        var context = new QueryContext(question.Today);
        var asked = AskedArguments.Of(toolCall.Arguments, question.Text);
        asked.NoteIn(context.Run);
        if (toolCall.Name == count.Name)
        {
            asked = asked.WithChart(QuerySpecReader.ChartArgument, question.Text, context.Run).WithSplit(_queries.Catalog, question, context.Run);
        }

        var result = await _queries.AnswerAsync(asked.Values, context, cancellationToken);
        // A list is answered with its rows, not with how many there are.
        return context.Run.AddedTo(asked.ToldIn(toolCall.Name == count.Name ? result : result with { KeyNumber = null }));
    }

    public async Task<ChatToolResult> RunAgainAsync(ChatToolCall toolCall, DateOnly askedOn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toolCall);

        if (toolCall.Name != definition.Tools.List.Name && toolCall.Name != definition.Tools.Count.Name)
        {
            return Unknown(toolCall);
        }

        var context = new QueryContext(askedOn);
        return context.Run.AddedTo(await _queries.AnswerAsync(toolCall.Arguments, context, cancellationToken));
    }

    private ChatToolResult Unknown(ChatToolCall toolCall) =>
        QueryTools.Failed($"There is no tool named '{toolCall.Name}'. Use {definition.Tools.List.Name}, {definition.Tools.Count.Name} or {definition.Tools.Help.Name}.");

    /// <summary>Whether the results hold what a rule is about.</summary>
    private bool Applies(RestLineCondition condition, IReadOnlyList<ChatToolResult> results) => condition switch
    {
        RestLineCondition.List => Says([.. results.Where(result => result.RecordCount > 0)], QueryResultWriter.ListHeading(_queries.Catalog)),
        RestLineCondition.Count => _queries.Catalogs.Any(catalog => Says(results, QueryResultWriter.GroupHeading(catalog))),
        RestLineCondition.Groups => Says(results, QueryResultWriter.GroupTotal),
        RestLineCondition.ChartSplit => Says(results, definition.Catalog.Charts!.SplitNote!),
        _ => true,
    };

    private static bool Says(IReadOnlyList<ChatToolResult> results, string text) =>
        results.Any(result => result.Content.Contains(text, StringComparison.Ordinal));

    /// <summary>The lines that hold with the sources that can be asked now.</summary>
    private static IEnumerable<string> Said(IEnumerable<RestLine> lines, IReadOnlyCollection<SourceId> offered, string bullet = "- ") =>
        lines.Where(line => line.OnlyWith.All(offered.Contains) && !line.OnlyWithout.Any(offered.Contains)).Select(line => bullet + line.Text);

    // The block ends where this application ends it, whatever the system wrote.
    private string Sealed(string content)
    {
        var end = $"</{definition.Texts.Answer.Tag}";
        return content.Replace(end, $"{end}_", StringComparison.OrdinalIgnoreCase);
    }
}
