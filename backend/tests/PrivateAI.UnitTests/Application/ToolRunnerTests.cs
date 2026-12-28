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

    [Fact]
    public async Task What_the_tool_found_out_about_its_run_is_written_down()
    {
        var details = new ToolRunDetails { Decisions = [new(ToolDecisionCode.UnknownValue, "rak")], RowsRead = 200 };

        await RunAsync(new StubToolbox("cek_stok", "kardus: 40") { Details = details }, "cek_stok");

        var run = Assert.Single(_log.Runs);
        Assert.Equal((1, 200), (run.RecordCount, run.Details.RowsRead));
        Assert.Equal(["UnknownValue:rak"], run.Details.Decisions.Select(decision => decision.ToString()));
    }

    /// <summary>What it really ran with, by name: "from" and "to" are the system's own names for the period the model wrote.</summary>
    [Fact]
    public async Task The_arguments_are_written_down_by_name()
    {
        var toolbox = new StubToolbox("cek_stok", "kardus: 40")
        {
            RanWith = new Dictionary<string, string> { ["barang"] = "BX-1", ["dateFrom"] = "2026-12-01" },
        };

        await RunAsync(toolbox, "cek_stok", arguments: [("barang", "kardus"), ("period", "bulan ini")]);

        Assert.Equal(["barang", "dateFrom"], Assert.Single(_log.Runs).Arguments);
    }

    /// <summary>The model may write anything where a name belongs, also what somebody is called.</summary>
    [Theory]
    [InlineData("warna", "warna")]
    [InlineData("warna_dus", "warna_dus")]
    [InlineData("Siti Aminah", "(other)")]
    [InlineData("siti aminah", "(other)")]
    [InlineData("K-002", "(other)")]
    [InlineData("0098383", "(other)")]
    [InlineData("a_name_that_goes_on_for_much_longer_than_any_field", "(other)")]
    public async Task A_name_of_an_argument_the_model_made_up_is_only_written_down_when_it_looks_like_one(string made, string written)
    {
        var toolbox = new StubToolbox("cek_stok", "kardus: 40")
        {
            LeavesOut = [made],
            Details = new ToolRunDetails { Decisions = [new(ToolDecisionCode.UnknownArgument, made)] },
        };

        await RunAsync(toolbox, "cek_stok", arguments: [("barang", "kardus"), (made, "x")]);

        var run = Assert.Single(_log.Runs);
        Assert.Equal(["barang", written], run.Arguments);
        Assert.Equal([written], run.LeftOut);
        Assert.Equal([$"UnknownArgument:{written}"], run.Details.Decisions.Select(decision => decision.ToString()));
    }

    [Fact]
    public async Task Every_log_gets_the_run()
    {
        var another = new RecordingToolRunLog();

        await RunAsync(new StubToolbox("cek_stok", "kardus: 40"), "cek_stok", others: [another]);

        Assert.Same(Assert.Single(_log.Runs), Assert.Single(another.Runs));
    }

    private Task<ChatToolResult> RunAsync(
        StubToolbox toolbox,
        string tool,
        CancellationToken? cancellationToken = null,
        IReadOnlyList<(string Name, string Value)>? arguments = null,
        IReadOnlyList<IToolRunLog>? others = null) =>
        new ToolRunner([_log, .. others ?? []], TimeProvider.System).RunAsync(
            Gudang, toolbox, new ChatToolCall(tool, (arguments ?? []).ToDictionary(argument => argument.Name, argument => argument.Value)), new AskedQuestion("sisa kardus?", new DateOnly(2026, 12, 24)), cancellationToken ?? Ct);
}
