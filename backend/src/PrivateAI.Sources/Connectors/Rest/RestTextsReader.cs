using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Querying;
using static PrivateAI.Sources.Connectors.Rest.RestFileText;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Reads 'tools' and 'texts' of a REST connector file, and the prompt files they name.</summary>
internal sealed partial class RestTextsReader(Func<string, string?> promptFile, Action<string, string> refuse)
{
    private const string ListCondition = "list";
    private const string CountCondition = "count";
    private const string GroupsCondition = "groups";
    private const string ChartSplitCondition = "chartSplit";

    private static readonly OrderedDictionary<string, RestLineCondition> Conditions = new(StringComparer.Ordinal)
    {
        [ListCondition] = RestLineCondition.List,
        [CountCondition] = RestLineCondition.Count,
        [GroupsCondition] = RestLineCondition.Groups,
        [ChartSplitCondition] = RestLineCondition.ChartSplit,
    };

    /// <summary>The names of the tools, for the test questions; those that are missing are refused with the tools.</summary>
    public static IReadOnlyCollection<string> ToolNames(ToolsContent? tools) =>
        [.. new[] { tools?.List?.Name, tools?.Count?.Name, tools?.Help?.Name }.OfType<string>()];

    /// <param name="chartsAreSplit">Whether a chart can be split another way than asked, which a rule for answers can be about.</param>
    public void Check(ToolsContent? tools, TextsContent? texts, bool chartsAreSplit)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        CheckTool("tools.list", tools?.List?.Name, tools?.List?.Description, names);
        CheckArguments("tools.list.arguments", tools?.List?.Arguments, QuerySpecReader.ListArguments);
        ConnectorFileChecks.CheckLookupTitle("tools.list.shown", tools?.List?.Shown, refuse);
        CheckTool("tools.count", tools?.Count?.Name, tools?.Count?.Description, names);
        CheckArguments("tools.count.arguments", tools?.Count?.Arguments, QuerySpecReader.CountArguments);
        if (tools?.Count?.Shown is not null)
        {
            refuse("tools.count.shown", "is only for 'tools.list': a count is called after what was counted.");
        }

        if (tools?.Count?.Arguments?.ContainsKey(QuerySpecReader.GroupArgument) != true)
        {
            refuse($"tools.count.arguments.{QuerySpecReader.GroupArgument}", "is required: what the rows can be counted by.");
        }

        CheckTool("tools.help", tools?.Help?.Name, tools?.Help?.Description, names);
        CheckPrompt("tools.help.text", tools?.Help?.Text);
        CheckLines("tools.help.lines", tools?.Help?.Lines, conditions: []);
        if (tools?.Help?.Answer is { } answer)
        {
            CheckAsked("tools.help.answer", answer.Asked, answer.Tag);
            CheckLines("tools.help.answer.rules", answer.Rules, conditions: []);
        }

        if (CheckPrompt("texts.instructions", texts?.Instructions) is { } instructions)
        {
            CheckTemplate("texts.instructions", instructions, "how to choose a tool", RestDates.Names, refuse);
        }

        CheckAnswer(texts?.Answer, chartsAreSplit);
        CheckFollowUp(texts?.FollowUp);
    }

    public RestTools Tools(ToolsContent tools) => new(
        Tool(tools.List!),
        Tool(tools.Count!),
        new RestHelpTool(tools.Help!.Name!, tools.Help.Description!.Trim(), Prompt(tools.Help.Text)!, Lines(tools.Help.Lines))
        {
            Answer = tools.Help.Answer is { } answer ? new RestHelpAnswer(answer.Asked!.Trim(), answer.Tag!, Lines(answer.Rules)) : null,
        });

    public RestTexts Texts(TextsContent texts) => new(
        Template(Prompt(texts.Instructions)),
        new RestAnswer(texts.Answer!.Asked!.Trim(), texts.Answer.Tag!, Lines(texts.Answer.Rules), texts.Answer.ChartCounts?.Trim()),
        new RestFollowUp(
            texts.FollowUp!.About!.Trim(),
            texts.FollowUp.Topic!.Trim(),
            Trimmed(texts.FollowUp.Rules),
            Trimmed(texts.FollowUp.Examples))
        {
            Keeps = Trimmed(texts.FollowUp.Keeps),
            AboutEveryone = texts.FollowUp.AboutEveryone is { } everyone ? new RestAboutEveryone(Trimmed(everyone.Words), everyone.NeverAdds!.Trim()) : null,
        });

    public static void CheckSources(string field, string key, List<string?>? ids, Action<string, string> refuse)
    {
        foreach (var id in (ids ?? []).Where(id => !SourceId.IsValid(id)))
        {
            refuse(field, $"has '{id}' in '{key}', which is not an answer source's id.");
        }
    }

    public static IReadOnlyList<SourceId> Sources(List<string?>? ids) => [.. (ids ?? []).Select(id => new SourceId(id!))];

    private static RestTool Tool(ToolContent tool) => new(
        tool.Name!,
        tool.Description!.Trim(),
        new OrderedDictionary<string, string>((tool.Arguments ?? []).Select(argument => KeyValuePair.Create(argument.Key, argument.Value!.Trim())), StringComparer.Ordinal))
    {
        Shown = ConnectorFileChecks.LookupTitle(tool.Shown),
    };

    private static IReadOnlyList<RestLine> Lines(List<LineContent?>? lines) =>
        [.. (lines ?? []).Select(line => new RestLine(line!.Text!.Trim(), When(line.When), Sources(line.OnlyWith), Sources(line.OnlyWithout)))];

    private static RestLineCondition When(string? condition) => condition is null ? RestLineCondition.Always : Conditions[condition];

    private void CheckTool(string path, string? name, string? description, HashSet<string> names)
    {
        if (name is null || !ToolName().IsMatch(name))
        {
            refuse($"{path}.name", "must be 2 to 64 lowercase letters, digits and '_', starting with a letter.");
        }
        else if (!names.Add(name))
        {
            refuse($"{path}.name", $"is '{name}', which another tool is called already.");
        }

        Require($"{path}.description", description, "what the model is told the tool does.", refuse);
    }

    private void CheckArguments(string path, OrderedDictionary<string, string?>? arguments, IReadOnlyList<string> known)
    {
        foreach (var (name, description) in arguments ?? [])
        {
            if (!known.Contains(name))
            {
                refuse($"{path}.{name}", $"is not an argument of this tool. There is only: {string.Join(", ", known)}; a field is offered by its 'description'.");
            }
            else
            {
                Require($"{path}.{name}", description, "what the model is told about the argument.", refuse);
            }
        }
    }

    private void CheckAsked(string path, string? asked, string? tag)
    {
        Require($"{path}.asked", asked, "who was asked for what, in English.", refuse);
        if (tag is null || !ToolName().IsMatch(tag))
        {
            refuse($"{path}.tag", "must be one word of lowercase letters, digits and '_': the tag the text is wrapped in.");
        }
    }

    private void CheckAnswer(AnswerContent? answer, bool chartsAreSplit)
    {
        CheckAsked("texts.answer", answer?.Asked, answer?.Tag);
        if (answer?.ChartCounts is { } counts && string.IsNullOrWhiteSpace(counts))
        {
            refuse("texts.answer.chartCounts", "must not be empty. Leave it out to say 'items' of the catalog.");
        }

        CheckLines("texts.answer.rules", answer?.Rules, [.. Conditions.Keys.Where(condition => chartsAreSplit || condition != ChartSplitCondition)]);
    }

    private void CheckFollowUp(FollowUpContent? followUp)
    {
        Require("texts.followUp.about", followUp?.About, "what a conversation is about, in English.", refuse);
        Require("texts.followUp.topic", followUp?.Topic, "the same in one word, in English.", refuse);
        CheckList("texts.followUp.rules", followUp?.Rules, refuse);
        CheckList("texts.followUp.examples", followUp?.Examples, refuse);
        CheckList("texts.followUp.keeps", followUp?.Keeps, refuse);
        if (followUp?.AboutEveryone is not { } everyone)
        {
            return;
        }

        CheckList("texts.followUp.aboutEveryone.words", everyone.Words, refuse);
        if (everyone.Words is not { Count: > 0 })
        {
            refuse("texts.followUp.aboutEveryone.words", "must hold at least one word that asks about everyone, such as \"siapa\".");
        }

        Require("texts.followUp.aboutEveryone.neverAdds", everyone.NeverAdds, "what the codes in the data are called, in English, such as \"item number\".", refuse);
    }

    /// <param name="conditions">What a line may depend on.</param>
    private void CheckLines(string field, List<LineContent?>? lines, IReadOnlyList<string> conditions)
    {
        foreach (var line in lines ?? [])
        {
            if (string.IsNullOrWhiteSpace(line?.Text))
            {
                refuse(field, "has a line without 'text'.");
            }

            if (line?.When is { } condition && !conditions.Contains(condition))
            {
                refuse(field, conditions.Count > 0
                    ? $"has '{condition}' in 'when', which must be one of: {string.Join(", ", conditions)}."
                    : "has a line with 'when', which only 'texts.answer.rules' can have.");
            }

            CheckSources(field, "onlyWith", line?.OnlyWith, refuse);
            CheckSources(field, "onlyWithout", line?.OnlyWithout, refuse);
        }
    }

    /// <summary>The text of the file a key names; <c>null</c> when it was refused.</summary>
    private string? CheckPrompt(string field, string? path)
    {
        if (path is null || !PromptPath().IsMatch(path))
        {
            refuse(field, "must name a file in the customer folder's 'prompts', such as \"prompts/gudang-instructions.md\".");
            return null;
        }

        if (Prompt(path) is { Length: > 0 } text)
        {
            return text;
        }

        refuse(field, $"names the file '{path}', which is missing or empty.");
        return null;
    }

    // The same text for the model whatever line endings Git or an editor wrote.
    private string? Prompt(string? path) => promptFile(path!)?.ReplaceLineEndings("\n").Trim();

    [GeneratedRegex(@"\A[a-z][a-z0-9_]{1,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ToolName();

    [GeneratedRegex(@"\Aprompts/[a-z0-9][a-z0-9-]*\.md\z", RegexOptions.CultureInvariant)]
    private static partial Regex PromptPath();
}
