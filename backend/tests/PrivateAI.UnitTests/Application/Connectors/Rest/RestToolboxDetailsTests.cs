using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>What the log is told about a question answered from rows: what the code decided, by code and field, never a value.</summary>
public sealed class RestToolboxDetailsTests
{
    private const string List = "daftar_barang";
    private const string Count = "jumlah_barang";

    private static readonly DateOnly Saturday = new(2026, 12, 26);

    private readonly FixedTimeProvider _clock = new(new(Saturday, new TimeOnly(12, 0), TimeSpan.Zero));
    private readonly FakeRowFeed _system = new(
        WarehouseFile.Item("B-01", "Kardus", "A", new DateOnly(2016, 12, 27)),
        WarehouseFile.Item("B-02", "Lakban", "B", new DateOnly(2024, 5, 1)),
        WarehouseFile.Item("B-03", "Palet kayu", "B"));

    private RestToolbox? _toolbox;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RestToolbox Toolbox => _toolbox ??= new RestToolbox(
        WarehouseFile.Read(),
        new RestConnection(WarehouseFile.Read(), _system, TestConnectors.DailyCopies(_clock), new RecordingConnectorCallLog(), _clock),
        [],
        _clock);

    [Theory]
    [InlineData("barang di rak A?", List, "rak", "A", "")]
    [InlineData("kalau Lakban saja?", List, "rak", "Lakban", "ReadAsOtherField:rak>barang")]
    [InlineData("barang di rak Z?", List, "rak", "Z", "UnknownValue:rak")]
    [InlineData("barang di rak A?", List, "rak", "bukan A", "ExceptionDropped:rak")]
    [InlineData("barang yang merah?", List, "warna", "merah", "UnknownArgument:warna")]
    [InlineData("barang yang tua?", List, "umur", "tua", "UnreadableValue:umur")]
    [InlineData("beberapa barang?", List, "teratas", "beberapa", "UnreadableValue:teratas")]
    [InlineData("barang per warna?", Count, "per", "warna", "UnreadableValue:per")]
    public async Task A_decision_is_a_code_with_the_field_it_is_about(string question, string tool, string argument, string value, string decision)
    {
        var result = await RunAsync(question, tool, (argument, value));

        Assert.Equal(decision.Length == 0 ? [] : [decision], Decisions(result));
        Assert.All(Decisions(result), written => Assert.DoesNotContain(value, written, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_chart_of_what_the_question_narrows_is_per_that_field()
    {
        var result = await RunAsync("grafik barang di rak B?", Count, ("jenis", "pie"), ("rak", "B"));

        Assert.Contains("ChartAdjusted:rak", Decisions(result));
    }

    [Fact]
    public async Task A_chart_that_could_not_be_drawn_is_written_down()
    {
        var result = await RunAsync("grafik barang?", Count, ("jenis", "pie"));

        Assert.Null(result.Chart);
        Assert.Contains("ChartNotDrawn", Decisions(result));
    }

    [Fact]
    public async Task It_says_how_many_rows_were_read_and_that_they_are_todays()
    {
        var result = await RunAsync("barang di rak A?", List, ("rak", "A"));

        Assert.Equal((3, null), (result.Details.RowsRead, result.Details.DataAsOf));
        Assert.Equal((null, null), (result.Details.PeriodFrom, result.Details.PeriodTo));
    }

    [Fact]
    public async Task While_the_system_is_down_it_says_from_which_day_the_rows_are()
    {
        await RunAsync("barang di rak A?", List, ("rak", "A"));
        _clock.Now = _clock.Now.AddDays(1);
        _system.Fail(RemoteToolServerError.TimedOut);

        var result = await RunAsync("barang di rak A?", List, ("rak", "A"));

        Assert.Equal(Saturday, result.Details.DataAsOf);
    }

    [Fact]
    public async Task Without_any_rows_the_system_was_not_available()
    {
        _system.Fail(RemoteToolServerError.TimedOut);

        var result = await RunAsync("barang di rak A?", List, ("rak", "A"));

        Assert.Equal((false, null), (result.Succeeded, result.Details.RowsRead));
        Assert.Equal(["SystemUnavailable"], Decisions(result));
    }

    private static IEnumerable<string> Decisions(ChatToolResult result) => result.Details.Decisions.Select(decision => decision.ToString());

    private Task<ChatToolResult> RunAsync(string question, string tool, params (string Name, string Value)[] arguments) =>
        Toolbox.RunAsync(
            new ChatToolCall(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value)), new AskedQuestion(question, Saturday), Ct);
}
