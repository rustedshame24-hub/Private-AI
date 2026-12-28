using System.Text.Json;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;

namespace PrivateAI.UnitTests.Application;

/// <summary>What holds for every tool of every kind of source: the two HR toolboxes and those of a connector, over MCP and over a REST API.</summary>
public sealed class ToolCatalogTests
{
    private const string NotAnArgument = "bukan_argumen";

    // The only arguments a tool requires are the attendance period.
    private const string ADay = "2026-12-01";

    private static readonly FixedTimeProvider Clock = new(new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Sources => ["attendance", "employees", "mcp", "rest"];

    [Theory]
    [MemberData(nameof(Sources))]
    public void The_catalogue_holds_exactly_the_tools_the_model_is_offered(string source)
    {
        var toolbox = ToolboxOf(source);

        Assert.NotEmpty(toolbox.Catalog);
        Assert.Equal(toolbox.Tools, toolbox.Catalog.Select(known => known.Tool), (offered, known) => offered.Name == known.Name && offered.Description == known.Description);
        Assert.All(toolbox.Catalog, known => Assert.Equal(ToolEffect.ReadsData, known.Effect));
        Assert.All(toolbox.Catalog, known => Assert.Matches("^[0-9a-f]{64}$", known.Version));
        Assert.Distinct(toolbox.Catalog.Select(known => known.Version));
    }

    /// <summary>An argument the tool does not have must not pass unnoticed: it is refused, or ignored with a note.</summary>
    [Theory]
    [MemberData(nameof(Sources))]
    public async Task An_argument_a_tool_does_not_have_is_refused_or_named_in_a_note(string source)
    {
        var toolbox = ToolboxOf(source);

        foreach (var tool in toolbox.Tools.Where(tool => tool.Parameters.Count > 0))
        {
            var arguments = tool.Parameters.Where(parameter => parameter.Required).ToDictionary(parameter => parameter.Name, _ => ADay);
            var result = await toolbox.RunAsync(new ChatToolCall(tool.Name, new Dictionary<string, string>(arguments) { [NotAnArgument] = "x" }), Question, Ct);

            Assert.Contains(NotAnArgument, result.Content, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task A_tool_that_is_not_in_the_catalogue_runs_nothing_and_the_tools_are_named(string source)
    {
        var toolbox = ToolboxOf(source);

        var result = await toolbox.RunAsync(new ChatToolCall("hapus_semua", new Dictionary<string, string>()), Question, Ct);

        Assert.False(result.Succeeded);
        Assert.All(toolbox.Tools, tool => Assert.Contains(tool.Name, result.Content, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(ToolEffect.ReadsData, ToolRisk.Low, false, "gudang:read")]
    [InlineData(ToolEffect.ChangesData, ToolRisk.High, true, "gudang:change")]
    public void Risk_approval_and_permission_follow_from_the_effect(ToolEffect effect, ToolRisk risk, bool needsApproval, string permission)
    {
        var tool = new CatalogTool(new ChatTool("cek_stok", "Lists stock.", []), effect, "0123456789abcdef");

        Assert.Equal((risk, needsApproval, permission), (tool.Risk, tool.NeedsApproval, tool.Permission(new SourceId("gudang"))));
    }

    [Fact]
    public void A_changed_description_or_parameter_is_another_version()
    {
        var tool = new ChatTool("cek_stok", "Lists stock.", [new("barang", "What to look up.", Required: false)]);

        string[] versions =
        [
            ToolDefinitionHash.Compute(tool),
            ToolDefinitionHash.Compute(tool with { Description = "Lists all stock." }),
            ToolDefinitionHash.Compute(tool with { Parameters = [new("barang", "What to look up.", Required: true)] }),
        ];

        Assert.Distinct(versions);
        Assert.Equal(versions[0], ToolDefinitionHash.Compute(tool with { }));
    }

    private static readonly AskedQuestion Question = new("sisa kardus?", new DateOnly(2026, 12, 24));

    private static IChatToolbox ToolboxOf(string source) => source switch
    {
        "attendance" => AttendanceTools.Empty(Clock),
        "employees" => EmployeesFile.Toolbox(hr: null, Clock),
        "rest" => new RestToolbox(
            WarehouseFile.Read(), new RestConnection(WarehouseFile.Read(), new FakeRowFeed(), TestConnectors.DailyCopies(Clock), new RecordingConnectorCallLog(), Clock), [], Clock),
        _ => Connector(),
    };

    private static ConnectorToolbox Connector()
    {
        var definition = McpConnectorReader.Read("gudang.json", """
            {
              "id": "gudang",
              "type": "mcp",
              "url": "http://gudang.test/mcp",
              "source": { "label": "Gudang", "description": "Made up for a test." },
              "tools": { "cek_stok": {} }
            }
            """);
        var schema = JsonDocument.Parse("""{"type":"object","properties":{"barang":{"type":"string"}}}""").RootElement.Clone();
        var tool = new RemoteTool("cek_stok", "Lists stock.", schema, OutputSchema: null);
        return new ConnectorToolbox(definition, [new ActiveTool(tool, ToolParameters.Read(schema).Parameters!, definition.Tools["cek_stok"])], new FakeToolServer());
    }
}
