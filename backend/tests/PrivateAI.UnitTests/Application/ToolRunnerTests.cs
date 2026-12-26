using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.UnitTests.Application;

/// <summary>The one place tool calls run: what is refused there, and what is written down.</summary>
public sealed class ToolRunnerTests
{
    private static readonly SourceId Gudang = new("gudang");

    private readonly RecordingToolRunLog _log = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_call_runs_and_is_written_down_once()
    {
        var toolbox = new StubToolbox("cek_stok", "kardus: 40");

        var result = await RunAsync(toolbox, "cek_stok");

        Assert.Equal("kardus: 40", result.Content);
        var run = Assert.Single(_log.Runs);
        Assert.Equal((Gudang, "cek_stok", ToolRunOutcome.Succeeded), (run.Source, run.Tool!.Tool.Name, run.Outcome));
    }

    [Fact]
    public async Task A_call_that_finds_nothing_out_is_written_down_as_failed()
    {
        var result = await RunAsync(new StubToolbox("cek_stok", "No such item.") { Succeeds = false }, "cek_stok");

        Assert.False(result.Succeeded);
        Assert.Equal(ToolRunOutcome.Failed, Assert.Single(_log.Runs).Outcome);
    }

    /// <summary>The names only: what the model filled in may be personal data.</summary>
    [Fact]
    public async Task What_was_left_out_is_written_down_by_name()
    {
        await RunAsync(new StubToolbox("cek_stok", "kardus: 40") { LeavesOut = ["rak"] }, "cek_stok");

        Assert.Equal(["rak"], Assert.Single(_log.Runs).LeftOut);
    }

    /// <summary>Such a tool is not offered either; this is the last check before it would run.</summary>
    [Fact]
    public async Task A_tool_that_changes_data_is_never_run()
    {
        var toolbox = new StubToolbox("hapus_stok", "deleted") { Effect = ToolEffect.ChangesData };

        var result = await RunAsync(toolbox, "hapus_stok");

        Assert.Empty(toolbox.Calls);
        Assert.False(result.Succeeded);
        Assert.Contains("was not run", result.Content, StringComparison.Ordinal);
        Assert.Equal(ToolRunOutcome.Refused, Assert.Single(_log.Runs).Outcome);
    }

    /// <summary>The model writes the name, so it could be anything, a person's name included.</summary>
    [Fact]
    public async Task A_name_the_model_made_up_is_not_written_down()
    {
        await RunAsync(new StubToolbox("cek_stok", "The tools are: cek_stok.") { Succeeds = false }, "cari_siti");

        var run = Assert.Single(_log.Runs);
        Assert.Null(run.Tool);
        Assert.Equal(ToolRunOutcome.UnknownTool, run.Outcome);
    }

    [Fact]
    public async Task A_cancelled_call_is_written_down_and_stays_cancelled()
    {
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(new StubToolbox("cek_stok", "x"), "cek_stok", stopped.Token));

        Assert.Equal(ToolRunOutcome.Stopped, Assert.Single(_log.Runs).Outcome);
    }

    private Task<ChatToolResult> RunAsync(StubToolbox toolbox, string tool, CancellationToken? cancellationToken = null) =>
        new ToolRunner(_log, TimeProvider.System).RunAsync(
            Gudang, toolbox, new ChatToolCall(tool, new Dictionary<string, string>()), new AskedQuestion("sisa kardus?", new DateOnly(2026, 12, 24)), cancellationToken ?? Ct);
}
