using System.Security.Cryptography;
using System.Text;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// What the model is told about the attendance of customers/demo is exactly what the answer quality was measured with,
/// when the attendance was still code (ADR-0029). A change of the file, its prompt files or the code that puts them
/// together shows here: measure the quality again (docs/panduan) before the new fingerprint goes in.
/// </summary>
public sealed class AttendanceFileTests
{
    private static readonly DateOnly Sunday = new(2026, 12, 20);

    /// <summary>A list from an earlier day and a count with a chart that was split another way, so every rule for an answer is there.</summary>
    private static readonly ChatToolResult[] EveryKindOfResult =
    [
        new("Data as of 2026-12-19: ...\nAttendance is complete through 2026-12-19: ...\nThe HR system lists 1 karyawan", true, 1),
        new($"{AttendanceTools.SplitByStatusNote}\nAttendance records per status", true, 1, new MessageChart(ChartKind.Pie, "x", ["a"], [new("b", [1])])),
    ];

    private readonly RestToolbox _tools = AttendanceTools.Empty(new FixedTimeProvider(new DateTimeOffset(Sunday, new TimeOnly(12, 0), TimeSpan.Zero)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_tools_are_those_that_were_measured()
    {
        var tools = _tools.Tools.Select(tool => $"{tool.Name}: {tool.Description}\n{string.Join('\n', tool.Parameters)}");

        AssertMeasured("2cb93e4e37957041", string.Join('\n', tools));
        Assert.Equal(3221, _tools.ReservedTokens);
    }

    /// <summary>Its examples have dates worked out from today: a day in the first week of a year is asked as well.</summary>
    [Theory]
    [InlineData("2026-12-20", "6be5006bcd905a14")]
    [InlineData("2027-01-01", "397d4c898e48fe86")]
    public void Choosing_a_tool_is_explained_as_measured(string today, string fingerprint) =>
        AssertMeasured(fingerprint, _tools.Instructions(DateOnly.ParseExact(today, "yyyy-MM-dd")));

    [Fact]
    public void Answering_is_explained_as_measured() =>
        AssertMeasured("94e3bf8898503733", _tools.AnswerInstructions(Sunday, EveryKindOfResult));

    [Fact]
    public async Task What_can_be_asked_is_said_as_measured()
    {
        var help = new ChatToolCall(AttendanceTools.HelpTool, new Dictionary<string, string>());

        var said = await _tools.RunAsync(help, new AskedQuestion("Not read by this tool.", Sunday), Ct);

        AssertMeasured("9bc3ebc6a8c256f0", said.Content);
    }

    [Fact]
    public void A_follow_up_is_rewritten_as_measured()
    {
        var guide = _tools.FollowUp;

        AssertMeasured("44ec6394b62ff4ff", string.Join('\n', [guide.About, guide.Topic, .. guide.Rules, .. guide.Examples]));
    }

    /// <summary>What the user reads about the source.</summary>
    [Fact]
    public void The_source_is_shown_to_the_user_as_before()
    {
        var info = AttendanceFile.Source(_tools).Info;

        Assert.Equal(("attendance", "Absensi", "sistem HR"), (info.Id.Value, info.Label, info.System));
        Assert.Equal(
            "Model mengambil data absensi dari sistem HR: jam masuk dan pulang, hadir, sakit, cuti. Bisa juga grafik: pie per status atau departemen, " +
            "batang per karyawan atau departemen, atau garis per tanggal, minggu, atau bulan.",
            info.About);
    }

    private static void AssertMeasured(string fingerprint, string text)
    {
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..fingerprint.Length];
        Assert.True(fingerprint == actual, $"This text is not the measured one any more; its fingerprint is now {actual}:\n{text}");
    }
}
