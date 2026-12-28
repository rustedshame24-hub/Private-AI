using System.Collections.Concurrent;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// The tools of the attendance file against <see cref="AttendanceToolbox"/>: what the model is offered and told, what every
/// call returns, and what the log gets, with the HR system up, down, and down with yesterday's copies.
/// </summary>
public sealed class AttendanceToolsFromFileTests
{
    private static readonly DateTimeOffset Sunday = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 12, 20);

    // Without a copy, the code told the model why the HR system failed; the file's tools only say that it could not be asked.
    private const string NotAvailable = "Tell the user that the attendance data is not available right now; do not guess.";

    private static readonly (string Name, string Value)[][] Periods =
    [
        [],
        [("dari", "2026-12-01"), ("sampai", "2026-12-18")],
        [("dari", "2026-12-02"), ("sampai", "2026-12-02")],
        [("dari", "2026-12-31"), ("sampai", "2026-12-01")],
        [("dari", "bulan ini")],
        [("sampai", "Desember 2026")],
        [("dari", "minggu lalu"), ("sampai", "minggu lalu")],
        [("dari", "Januari"), ("sampai", "Desember 2026")],
        [("dari", "2026-09-01"), ("sampai", "2026-12-31")],
        [("dari", "2024-01-01"), ("sampai", "2026-12-31")],
        [("dari", "2027-01-01"), ("sampai", "2027-01-31")],
        [("dari", "kapan saja"), ("sampai", "2026-12-31")],
        [("dari", "semua karyawan"), ("sampai", "-")],
        [("dari", "2026-10-01"), ("sampai", "2026-12-31")],
    ];

    private readonly FixedTimeProvider _clock = new(Sunday);
    private readonly FakeAttendanceFeed _hr = new();
    private readonly FakeEmployeeFeed _employees = new();

    public AttendanceToolsFromFileTests()
    {
        _hr.Records.AddRange(DummyAttendance.Records);
        _hr.Records.Add(People.Budi(20));
        _hr.Summary.AddRange(DummyAttendance.Summary);
        _employees.Employees.AddRange(Employees.All);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_model_is_offered_the_same_tools()
    {
        var (code, file) = Tools();

        Assert.Equal(Offered(code), Offered(file));
        Assert.Equal(code.ReservedTokens, file.ReservedTokens);
        Assert.Equal(code.Catalog.Select(tool => (tool.Effect, tool.Version)), file.Catalog.Select(tool => (tool.Effect, tool.Version)));
        Assert.Equal(code.HelpCall("kamu bisa apa saja?")?.Name, file.HelpCall("kamu bisa apa saja?")?.Name);
    }

    [Fact]
    public void Choosing_a_tool_is_explained_with_the_same_words_on_every_day()
    {
        var (code, file) = Tools();

        for (var day = new DateOnly(2026, 1, 1); day <= new DateOnly(2028, 3, 1); day = day.AddDays(1))
        {
            Assert.Equal(code.Instructions(day), file.Instructions(day));
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public async Task Every_call_gives_the_same_result(int daysLater, bool isDown)
    {
        var (code, file) = Tools();
        if (daysLater > 0)
        {
            // Yesterday's copies are there of everything but October.
            foreach (var tools in new IChatToolbox[] { code, file })
            {
                await tools.RunAsync(new("jumlah_absensi", new Dictionary<string, string> { ["dari"] = "2026-11-01", ["sampai"] = "2026-12-31", ["per"] = "kota" }), Asked, Ct);
                await tools.RunAsync(new("jumlah_absensi", new Dictionary<string, string> { ["dari"] = "2026-01-01", ["sampai"] = "2026-12-31" }), Asked, Ct);
            }

            _clock.Now = Sunday.AddDays(daysLater);
        }

        _hr.Failure = _employees.Failure = isDown ? new AttendanceSourceException("The HR API returned HTTP 503.") : null;

        var question = Asked with { Today = Today.AddDays(daysLater) };
        var calls = Calls().SelectMany(arguments => new[] { new ChatToolCall("data_absensi", arguments), new ChatToolCall("jumlah_absensi", arguments) }).ToList();
        var different = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(calls, Ct, async (call, cancellationToken) =>
        {
            var (expected, actual) = (Result(await code.RunAsync(call, question, cancellationToken)), Result(await file.RunAsync(call, question, cancellationToken)));
            if (expected != actual)
            {
                different.Add($"{string.Join(", ", call.Arguments.Select(argument => $"{argument.Key}={argument.Value}"))}\n--- code\n{expected}\n--- file\n{actual}");
            }
        });

        Assert.True(calls.Count > 4_000, $"Only {calls.Count} calls were made.");
        Assert.True(different.IsEmpty, $"{different.Count} of {calls.Count} calls give another result, such as:\n{string.Join("\n\n", different.OrderBy(text => text.Length).Take(3))}");
    }

    [Fact]
    public async Task A_call_that_is_none_and_the_help_give_the_same_result()
    {
        var (code, file) = Tools();

        foreach (var tool in new[] { "bantuan_absensi", "data_gaji" })
        {
            var call = new ChatToolCall(tool, new Dictionary<string, string> { ["dari"] = "besok" });
            Assert.Equal(Result(await code.RunAsync(call, Asked, Ct)), Result(await file.RunAsync(call, Asked, Ct)));
        }
    }

    /// <summary>A "bukan" that the question does not have is left out by both.</summary>
    [Fact]
    public async Task What_the_question_does_not_ask_is_left_out_the_same_way()
    {
        var (code, file) = Tools();
        var call = new ChatToolCall("data_absensi", new Dictionary<string, string> { ["dari"] = "bulan ini", ["dept"] = "bukan Gudang", ["kota"] = "bukan Bekasi" });
        var question = new AskedQuestion("absensi gudang bulan ini", Today);

        var (expected, actual) = (await code.RunAsync(call, question, Ct), await file.RunAsync(call, question, Ct));

        Assert.Equal(["kota"], actual.LeftOut);
        Assert.Equal(expected.LeftOut, actual.LeftOut);
        Assert.Equal(expected.Arguments, actual.Arguments);
        Assert.Equal(Result(expected), Result(actual));
    }

    /// <summary>Every kind of result, alone and together, so every rule for an answer is there in every order.</summary>
    [Fact]
    public async Task Answering_is_explained_with_the_same_words()
    {
        var (code, file) = Tools();
        var help = await code.RunAsync(new("bantuan_absensi", new Dictionary<string, string>()), Asked, Ct);
        var chart = new MessageChart(ChartKind.Pie, "x", ["a"], [new("b", [1])]);
        ChatToolResult[] results =
        [
            help,
            await code.RunAsync(new("data_absensi", new Dictionary<string, string> { ["dari"] = "bulan ini", ["status"] = "sakit" }), Asked, Ct),
            await code.RunAsync(new("data_absensi", new Dictionary<string, string> { ["dari"] = "2026-12-01", ["sampai"] = "2026-12-05", ["karyawan"] = "Tidak Ada" }), Asked, Ct),
            await code.RunAsync(new("jumlah_absensi", new Dictionary<string, string> { ["dari"] = "bulan ini", ["per"] = "karyawan", ["jenis"] = "pie" }), Asked, Ct),
            await code.RunAsync(new("jumlah_absensi", new Dictionary<string, string> { ["dari"] = "2026-01-01", ["sampai"] = "2026-12-31", ["per"] = "dept" }), Asked, Ct),
            new("Data as of 2026-12-19: ...", Succeeded: true, 1, chart),
            new("Not found.", Succeeded: false, 0),
        ];
        Assert.Contains(results, result => result.Content.Contains(AttendanceFields.PieSplitByStatusNote, StringComparison.Ordinal));

        for (var chosen = 0; chosen < 1 << results.Length; chosen++)
        {
            ChatToolResult[] some = [.. results.Where((_, index) => (chosen & (1 << index)) != 0)];
            Assert.Equal(code.AnswerInstructions(Today, some), file.AnswerInstructions(Today, some));
        }
    }

    private static AskedQuestion Asked { get; } = new("absensi siapa saja, bukan yang lain?", Today);

    private static IEnumerable<IReadOnlyDictionary<string, string>> Calls() =>
        Periods.SelectMany((period, index) =>
            AttendanceQuestions.Some.Where((_, question) => index is 1 or 3 or 8 || question % 7 == index % 7).Select(arguments => period.Concat(arguments.Select(argument => (argument.Key, argument.Value))).ToDictionary()));

    private (AttendanceToolbox Code, RestToolbox File) Tools()
    {
        // The code asks again for every question; the file's policy is tested with the connection.
        var definition = AttendanceFile.Definition with { FailurePolicy = new ConnectorFailurePolicy(Retries: 0, FailuresBeforePause: int.MaxValue, Pause: TimeSpan.Zero) };
        return (
            AttendanceTools.Create(_hr, _employees, _clock),
            new RestToolbox(definition, AttendanceFile.Connection(_hr, _employees, _clock, definition), [AttendanceFile.Id, new SourceId("employees")], _clock));
    }

    private static string Offered(IChatToolbox tools) =>
        string.Join('\n', tools.Tools.Select(tool => $"{tool.Name}: {tool.Description}\n{string.Join('\n', tool.Parameters)}"));

    private static string Result(ChatToolResult result)
    {
        var content = result.Content.EndsWith(NotAvailable, StringComparison.Ordinal) ? NotAvailable : result.Content;
        var chart = result.Chart is { } drawn
            ? $"{drawn.Kind} {drawn.Title}: {string.Join(", ", drawn.Categories)} | {string.Join(" | ", drawn.Series.Select(series => $"{series.Name} {string.Join(", ", series.Values)}"))}"
            : "no chart";
        var log = result.Details is { } details
            ? $"{string.Join(", ", details.Decisions)}; {details.RowsRead} rows as of {details.DataAsOf:yyyy-MM-dd}; {details.PeriodFrom:yyyy-MM-dd} to {details.PeriodTo:yyyy-MM-dd}"
            : "no details";
        return $"{result.Succeeded}, {result.RecordCount} records, {chart}, {log}\n{content}";
    }
}
