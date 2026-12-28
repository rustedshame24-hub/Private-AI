using System.Globalization;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using static PrivateAI.UnitTests.Application.Connectors.Rest.FakePeriodFeed;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// Where a question about a period gets its rows: whole months, kept for the day, for periods up to three months; the system's
/// own counts for longer ones. Today is Sunday 20 December 2026.
/// </summary>
public sealed class RestPeriodRowsTests
{
    private const string OrdersPath = "api/pesanan";
    private const string CountsPath = "api/pesanan/rekap";
    private const string GoodsPath = "api/barang";

    // Midday UTC, so the local date is 2026-12-20 in every time zone from UTC-11 to UTC+11.
    private static readonly DateTimeOffset Sunday = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly FixedTimeProvider _clock = new(Sunday);
    private readonly FakePeriodFeed _system = new();
    private readonly RecordingConnectorCallLog _calls = new();
    private RestConnection? _connection;

    public RestPeriodRowsTests()
    {
        _system.Orders.AddRange(
        [
            Order("1", "B-01", "Kardus", "A", December(2)),
            Order("2", "B-02", "Lakban", "B", December(3), "Tertunda"),
            Order("3", "B-05", "Tali", "A", December(18)),
            Order("4", "B-01", "Kardus", "A", December(20)),
            Order("5", "B-01", "Kardus", "A", new DateOnly(2026, 11, 30)),
        ]);
        _system.Goods.AddRange([Item("B-01", "Garut", new DateOnly(2020, 1, 5)), Item("B-02", "Solo")]);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RestConnection Connection => _connection ??= new RestConnection(Definition, _system, TestConnectors.DailyCopies(_clock), _calls, _clock);

    private RestConnectorDefinition Definition { get; set; } =
        OrdersFile.Read() with { FailurePolicy = new ConnectorFailurePolicy(Retries: 0, FailuresBeforePause: 2, Pause: TimeSpan.FromMinutes(1)) };

    private RestPeriodRows Rows => new(Definition, Connection, _clock);

    // --- Which data a period is answered from ---

    [Theory]
    [InlineData("2026-12-01", "2026-12-18", PeriodSource.Rows)]
    [InlineData("2026-10-01", "2026-12-31", PeriodSource.Rows)]
    [InlineData("2026-10-15", "2027-01-14", PeriodSource.Counts)]
    [InlineData("2026-09-01", "2026-12-31", PeriodSource.Counts)]
    [InlineData("2025-01-01", "2026-12-31", PeriodSource.Counts)]
    [InlineData("2024-12-01", "2026-12-31", PeriodSource.TooLong)]
    public void Up_to_three_months_are_answered_from_the_rows_and_longer_periods_from_the_counts(string first, string last, PeriodSource source) =>
        Assert.Equal(source, Rows.SourceOf(Day(first), Day(last)));

    [Fact]
    public void Without_counts_every_period_up_to_the_most_is_answered_from_the_rows()
    {
        Definition = Definition with { Catalog = Definition.Catalog with { Rollup = null } };

        Assert.Equal(PeriodSource.Rows, Rows.SourceOf(Day("2025-01-01"), Day("2026-12-31")));
        Assert.Equal(PeriodSource.TooLong, Rows.SourceOf(Day("2024-12-01"), Day("2026-12-31")));
    }

    // --- Rows ---

    [Fact]
    public async Task A_period_within_one_month_asks_for_that_whole_month()
    {
        var found = await Rows.RowsAsync(December(1), December(18), withJoined: false, Ct);

        Assert.Equal([(December(1), December(31))], _system.Periods(OrdersPath));
        Assert.Equal(["1", "2", "3"], Numbers(found));
    }

    [Fact]
    public async Task A_period_over_two_months_asks_for_each_and_keeps_only_its_days()
    {
        var found = await Rows.RowsAsync(new(2026, 11, 25), December(3), withJoined: false, Ct);

        Assert.Equal([(new(2026, 11, 1), new(2026, 11, 30)), (December(1), December(31))], _system.Periods(OrdersPath));
        Assert.Equal(["1", "2", "5"], Numbers(found));
    }

    [Fact]
    public async Task Later_questions_the_same_day_use_the_kept_month_and_the_next_day_asks_again()
    {
        await Rows.RowsAsync(December(1), December(18), withJoined: false, Ct);
        await Rows.RowsAsync(December(7), December(11), withJoined: false, Ct);

        _clock.Now = Sunday.AddDays(1);
        await Rows.RowsAsync(December(7), December(11), withJoined: false, Ct);

        Assert.Equal(2, _system.Asked.Count);
    }

    [Fact]
    public async Task Rows_of_the_day_the_month_was_fetched_on_are_left_out_as_they_are_not_complete_yet()
    {
        var reachingToday = await Rows.RowsAsync(December(1), December(31), withJoined: false, Ct);
        var before = await Rows.RowsAsync(December(1), December(18), withJoined: false, Ct);

        Assert.DoesNotContain("4", Numbers(reachingToday));
        Assert.Equal(December(19), reachingToday.DataThrough);
        Assert.Null(before.DataThrough);
    }

    [Fact]
    public async Task A_list_that_is_complete_at_once_keeps_the_day_it_was_fetched_on()
    {
        var orders = Definition.Data["orders"];
        Definition = Definition with
        {
            Data = new Dictionary<string, RestData>(Definition.Data) { ["orders"] = orders with { Period = orders.Period! with { SkipsFetchDay = false } } },
        };

        var found = await Rows.RowsAsync(December(1), December(31), withJoined: false, Ct);

        Assert.Contains("4", Numbers(found));
        Assert.Null(found.DataThrough);
    }

    [Fact]
    public async Task A_month_that_has_not_begun_is_not_asked_for()
    {
        var found = await Rows.RowsAsync(new(2027, 1, 1), new(2027, 1, 31), withJoined: false, Ct);

        Assert.Empty(_system.Asked);
        Assert.Empty(found.Rows);
        Assert.Equal(December(19), found.DataThrough);
    }

    [Fact]
    public async Task When_the_system_is_down_the_earlier_copy_is_used_and_says_from_which_day_it_is()
    {
        await Rows.RowsAsync(December(1), December(18), withJoined: false, Ct);
        _clock.Now = Sunday.AddDays(1);
        _system.Down.Add(OrdersPath);

        var found = await Rows.RowsAsync(December(1), December(31), withJoined: false, Ct);

        Assert.Equal(["1", "2", "3"], Numbers(found));
        Assert.Equal((December(20), December(19)), (found.DataAsOf, found.DataThrough));
    }

    [Fact]
    public async Task Without_an_earlier_copy_the_failure_is_passed_on()
    {
        _system.Down.Add(OrdersPath);

        await Assert.ThrowsAsync<RemoteToolServerException>(() => Rows.RowsAsync(December(1), December(18), withJoined: false, Ct));
    }

    // --- The joined list ---

    [Fact]
    public async Task The_other_list_is_joined_by_the_column_both_have_when_it_is_asked_for()
    {
        var found = await Rows.RowsAsync(December(1), December(18), withJoined: true, Ct);

        Assert.Equal(["Garut", "Solo", null], found.Rows.OrderBy(row => row.Text("nomor")).Select(row => row.Joined?.Text("asal"))); // B-05 is not in it
        Assert.Equal("Kardus", found.Rows.Single(row => row.Text("nomor") == "1").Text("nama"));
    }

    [Fact]
    public async Task The_other_list_is_not_fetched_when_the_question_needs_none_of_it()
    {
        var found = await Rows.RowsAsync(December(1), December(18), withJoined: false, Ct);

        Assert.DoesNotContain(_system.Asked, asked => asked.Path == GoodsPath);
        Assert.All(found.Rows, row => Assert.Null(row.Joined));
    }

    [Fact]
    public async Task An_earlier_copy_of_the_other_list_also_says_from_which_day_it_is()
    {
        await Rows.RowsAsync(December(1), December(18), withJoined: true, Ct);
        _clock.Now = Sunday.AddDays(1);
        _system.Down.Add(GoodsPath);

        var found = await Rows.RowsAsync(December(1), December(18), withJoined: true, Ct);

        Assert.Equal(December(20), found.DataAsOf);
        Assert.Contains(found.Rows, row => row.Joined?.Text("asal") == "Garut");
    }

    // --- The system's counts ---

    [Fact]
    public async Task A_year_asks_for_the_counts_of_each_whole_month()
    {
        _system.Counts.AddRange([Count("2026-12", "A", "Selesai", 27), Count("2026-03", "A", "Selesai", 40)]);

        var found = await Rows.CountsAsync(new(2026, 1, 15), new(2026, 12, 10), Ct);

        Assert.Equal(
            Enumerable.Range(1, 12).Select(month => (new DateOnly(2026, month, 1), new DateOnly(2026, month, 1).AddMonths(1).AddDays(-1))), _system.Periods(CountsPath));
        Assert.Equal([27, 40], found.Rows.Select(row => row.Number("jumlah")!.Value).Order());
        Assert.DoesNotContain(_system.Asked, asked => asked.Path == OrdersPath);
    }

    [Fact]
    public async Task Counts_of_months_that_have_not_begun_are_not_asked_for_and_the_rest_is_kept_for_the_day()
    {
        await Rows.CountsAsync(new(2026, 9, 1), new(2027, 2, 28), Ct);
        await Rows.CountsAsync(new(2026, 9, 1), new(2026, 12, 31), Ct);

        Assert.Equal([9, 10, 11, 12], _system.Periods(CountsPath).Select(period => period.First.Month));
    }

    [Fact]
    public async Task Earlier_counts_are_used_when_the_system_is_down()
    {
        _system.Counts.Add(Count("2026-12", "A", "Selesai", 27));
        await Rows.CountsAsync(new(2026, 9, 1), new(2026, 12, 31), Ct);
        _clock.Now = Sunday.AddDays(1);
        _system.Down.Add(CountsPath);

        var found = await Rows.CountsAsync(new(2026, 9, 1), new(2026, 12, 31), Ct);

        Assert.Equal((27, December(20)), (Assert.Single(found.Rows).Number("jumlah"), found.DataAsOf));
    }

    // --- The connection ---

    /// <summary>So the first question finds them, and the status says whether the system answers.</summary>
    [Fact]
    public async Task At_the_start_the_current_month_is_fetched()
    {
        await Connection.ConnectAsync(Ct);

        Assert.Equal([(OrdersPath, (DateOnly?)December(1), (DateOnly?)December(31))], _system.Asked);
        Assert.True(Connection.Status.Connected);
    }

    [Fact]
    public async Task Each_month_asked_for_is_written_down_with_its_period()
    {
        await Rows.RowsAsync(new(2026, 11, 25), December(3), withJoined: true, Ct);

        Assert.Equal(
            [("goods", null), ("orders", "2026-11-01"), ("orders", "2026-12-01")],
            _calls.Calls.Select(call => (call.Operation, call.Period is { } period ? RestFields.Written(period.First) : null)).Order());
    }

    /// <summary>The months of one question fail together; that is one time the system did not answer, not three.</summary>
    [Fact]
    public async Task Months_that_fail_together_count_as_one_failure()
    {
        _system.Down.Add(OrdersPath);
        _system.AnswersAfter = 3;

        await Assert.ThrowsAsync<RemoteToolServerException>(() => Rows.RowsAsync(new(2026, 10, 1), December(18), withJoined: false, Ct));
        _system.Down.Clear();
        var found = await Rows.RowsAsync(December(1), December(18), withJoined: false, Ct);

        Assert.Equal(3, found.Rows.Count); // one more failure and it would be left alone for a minute
    }

    private static DateOnly December(int day) => new(2026, 12, day);

    private static DateOnly Day(string day) => DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static IEnumerable<string?> Numbers(PeriodRows found) => found.Rows.Select(row => row.Text("nomor")).Order();
}
