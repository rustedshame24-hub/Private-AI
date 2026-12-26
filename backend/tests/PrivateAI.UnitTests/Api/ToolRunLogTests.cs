using Microsoft.Extensions.Logging;
using PrivateAI.API.Chat;
using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.UnitTests.Api.Pipeline;

namespace PrivateAI.UnitTests.Api;

/// <summary>The log line of a tool call.</summary>
public sealed class ToolRunLogTests
{
    private static readonly CatalogTool Tool = new(new ChatTool("cek_stok", "Lists stock.", []), ToolEffect.ReadsData, new string('a', 64));

    private readonly RecordingLogger<ToolRunLog> _logger = new();

    [Fact]
    public void It_names_the_source_the_tool_its_version_the_time_and_the_outcome()
    {
        Write(Tool, ToolRunOutcome.Succeeded);

        Assert.Equal((LogLevel.Information, "Tool gudang/cek_stok (version aaaaaaaaaaaa): Succeeded in 120 ms", null), Assert.Single(_logger.Lines));
    }

    [Fact]
    public void A_name_the_model_made_up_is_a_warning_without_that_name()
    {
        Write(tool: null, ToolRunOutcome.UnknownTool);

        Assert.Equal((LogLevel.Warning, "Tool gudang/(unknown tool) (version -): UnknownTool in 120 ms", null), Assert.Single(_logger.Lines));
    }

    [Fact]
    public void What_was_left_out_is_a_line_of_its_own()
    {
        Write(Tool, ToolRunOutcome.Succeeded, "rak", "period");

        Assert.Equal((LogLevel.Information, "Tool gudang/cek_stok ran without what the question does not mention: rak, period", null), _logger.Lines[^1]);
        Assert.Equal(2, _logger.Lines.Count);
    }

    private void Write(CatalogTool? tool, ToolRunOutcome outcome, params string[] leftOut) =>
        new ToolRunLog(_logger).Write(new ToolRun(new SourceId("gudang"), tool, TimeSpan.FromMilliseconds(120), outcome) { LeftOut = leftOut });
}
