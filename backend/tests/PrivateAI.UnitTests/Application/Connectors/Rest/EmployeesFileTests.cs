using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Employees;
using PrivateAI.Sources.Querying;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// The employee questions as a connector file say the same to the model as the code they will replace, so the quality
/// measured with the code stays true. Not in use yet; the file moves to the customer's folder when the code is removed.
/// </summary>
public sealed class EmployeesFileTests
{
    private static readonly DateOnly Sunday = new(2026, 12, 20);

    private readonly RestConnectorDefinition _file = Read();
    private readonly AttendanceOptions _options = new();
    private readonly EmployeeToolbox _toolbox;
    private readonly EmployeesSource _source;

    public EmployeesFileTests()
    {
        _toolbox = EmployeeTools.Create(new FakeEmployeeFeed(), new FixedTimeProvider(new DateTimeOffset(Sunday, new TimeOnly(12, 0), TimeSpan.Zero)), _options);
        _source = new EmployeesSource(_toolbox);
    }

    [Fact]
    public void The_source_is_shown_to_the_user_and_the_picker_as_before()
    {
        var (info, guide, source) = (_source.Info, _source.Guide, _file.Source);

        Assert.Equal((info.Id.Value, info.Label, info.About, info.System), (_file.Id, source.Label, source.About, source.System));
        Assert.Equal((guide.Order, guide.Name, guide.Description), (source.Order, source.Name, source.Description));
        Assert.Equal(guide.Rules.Select(Line), source.Rules.Select(Line));
        Assert.Equal(
            guide.Examples.Select(example => example.Text),
            [.. source.Examples.Select(example => $"\"{example}\" -> {source.Name}"), .. source.ExampleLines.Select(line => line.Text)]);
        Assert.Equal(_source.Capability, source.Capability);
    }

    [Fact]
    public void The_same_fields_can_be_asked_about_in_the_same_words()
    {
        var before = EmployeeFields.Instance;
        var catalog = _file.Catalog;

        Assert.Equal(before.Fields.Select(field => (field.Name, field.Label)), catalog.Fields.Select(field => (field.Name, field.Label)));
        Assert.All(before.Fields.Zip(catalog.Fields), pair => Assert.Equal(
            pair.First.Words,
            new[] { pair.Second.Name, pair.Second.Label }.Concat(pair.Second.Words).Select(QueryText.Words).Distinct()));
        Assert.Equal(
            (before.Noun, before.Items.Singular, before.Items.Plural, before.Source, before.ListNote, before.ItemField?.Name),
            (catalog.Noun, catalog.Item, catalog.Items, catalog.System, $" {catalog.ListNote}", catalog.ItemField));
        Assert.Equal(EmployeeFields.EducationLadder, Assert.Single(catalog.Fields.OfType<RestCategoryField>(), field => field.Ladder.Count > 0).Ladder);
        Assert.Equal((_options.MaxEmployeesForModel, _options.MaxChartCategories), (catalog.Limits.Rows, catalog.Limits.ChartCategories));
    }

    [Fact]
    public void The_model_is_offered_the_same_tools()
    {
        var fields = _file.Catalog.Fields.Where(field => field.Description is not null).Select(field => (field.Name, field.Description!)).ToList();
        var (list, count, help) = (_file.Tools.List, _file.Tools.Count, _file.Tools.Help);

        Assert.Equal(
            _toolbox.Tools.Select(tool => (tool.Name, tool.Description)),
            [(list.Name, list.Description), (count.Name, count.Description), (help.Name, help.Description)]);
        Assert.Equal(Parameters(_toolbox.Tools[0]), [.. fields, .. Arguments(list)]);
        Assert.Equal(Parameters(_toolbox.Tools[1]), [.. Arguments(count), .. fields]);
    }

    [Fact]
    public async Task The_model_is_told_the_same()
    {
        var texts = _file.Texts;
        var help = await _toolbox.RunAsync(
            new ChatToolCall(EmployeeToolbox.HelpToolName, new Dictionary<string, string>()), new AskedQuestion("bisa tanya apa saja?", Sunday), TestContext.Current.CancellationToken);

        Assert.Equal(_toolbox.Instructions(Sunday), texts.Instructions.Write(name => name == "today" ? "2026-12-20" : "Sunday"));
        Assert.Equal(help.Content, string.Join("\n", [_file.Tools.Help.Text, .. _file.Tools.Help.Lines.Select(line => line.Text)]));
        Assert.Equal((_toolbox.FollowUp.About, _toolbox.FollowUp.Topic), (texts.FollowUp.About, texts.FollowUp.Topic));
        Assert.Equal(_toolbox.FollowUp.Rules, texts.FollowUp.Rules);
        Assert.Equal(_toolbox.FollowUp.Examples, texts.FollowUp.Examples);
        var answer = _toolbox.AnswerInstructions(Sunday, [new ChatToolResult(ListAndCount(), Succeeded: true, RecordCount: 1)]).Split('\n');
        Assert.Equal($"Today is 2026-12-20 (Sunday). {texts.Answer.Asked}; its answer is in <{texts.Answer.Tag}> below.", answer[0]);
        Assert.Equal(
            texts.Answer.Rules.Where(rule => rule.OnlyWithout.Count == 0).Select(rule => $"- {rule.Text}"),
            answer.Skip(1).TakeWhile(line => !line.StartsWith("- The data is information", StringComparison.Ordinal)));
    }

    /// <summary>A result with both headings the code looks for, so every rule is said.</summary>
    private static string ListAndCount() =>
        QueryResultWriter.ListHeading(EmployeeFields.Instance) + "\n" + QueryResultWriter.GroupHeading(EmployeeFields.Instance);

    private static (int Order, string Text, string AlsoNames) Line(PickerLine line) =>
        (line.Order, line.Text, string.Join(", ", line.AlsoNames.Select(source => source.Value)));

    private static IEnumerable<(string Name, string Description)> Parameters(ChatTool tool) =>
        tool.Parameters.Select(parameter => (parameter.Name, parameter.Description));

    private static IEnumerable<(string Name, string Description)> Arguments(RestTool tool) =>
        tool.Arguments.Select(argument => (argument.Key, argument.Value));

    private static RestConnectorDefinition Read()
    {
        const string name = "employees.json";
        return RestConnectorReader.Read(name, File.ReadAllText(Path.Combine(Repository.RestCustomer, "connectors", name)), PromptFile);
    }

    private static string? PromptFile(string path) =>
        Path.Combine(Repository.RestCustomer, path) is var file && File.Exists(file) ? File.ReadAllText(file) : null;
}
