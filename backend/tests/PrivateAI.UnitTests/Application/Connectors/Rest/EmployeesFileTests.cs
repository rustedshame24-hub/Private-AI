using System.Security.Cryptography;
using System.Text;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// What the model is told about the employees of customers/demo is exactly what the answer quality was measured with, when
/// the employees were still code (ADR-0028). A change of the file, its prompt files or the code that puts them together
/// shows here: measure the quality again (docs/panduan) before the new fingerprint goes in.
/// </summary>
public sealed class EmployeesFileTests
{
    private static readonly DateOnly Sunday = new(2026, 12, 20);

    /// <summary>A list from an earlier day and a count with a chart, so every rule for an answer is there.</summary>
    private static readonly ChatToolResult[] EveryKindOfResult =
    [
        new("Data as of 2026-12-19: ...\nThe HR system lists 1 employee", true, 1),
        new("Employees per departemen", true, 1, new MessageChart(ChartKind.Pie, "x", ["a"], [new("b", [1])])),
    ];

    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(Sunday, new TimeOnly(12, 0), TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_tools_are_those_that_were_measured()
    {
        var tools = Tools().Tools.Select(tool => $"{tool.Name}: {tool.Description}\n{string.Join('\n', tool.Parameters)}");

        AssertMeasured("d5150b5ace65b0e6", string.Join('\n', tools));
        Assert.Equal(3019, Tools().ReservedTokens);
    }

    [Fact]
    public void Choosing_a_tool_is_explained_as_measured() => AssertMeasured("c1e51f11d6394562", Tools().Instructions(Sunday));

    [Theory]
    [InlineData(true, "d72d070e330be347")]
    [InlineData(false, "803fe1d984d5f3f8")]
    public void Answering_is_explained_as_measured(bool attendanceIsOffered, string fingerprint) =>
        AssertMeasured(fingerprint, Tools(attendanceIsOffered).AnswerInstructions(Sunday, EveryKindOfResult));

    [Theory]
    [InlineData(true, "22c9cf8cb97f474b")]
    [InlineData(false, "c7805af00db6b8cb")]
    public async Task What_can_be_asked_is_said_as_measured(bool attendanceIsOffered, string fingerprint)
    {
        var help = new ChatToolCall(EmployeesFile.HelpTool, new Dictionary<string, string>());

        var said = await Tools(attendanceIsOffered).RunAsync(help, new AskedQuestion("Not read by this tool.", Sunday), Ct);

        AssertMeasured(fingerprint, said.Content);
    }

    [Fact]
    public void A_follow_up_is_rewritten_as_measured()
    {
        var guide = Tools().FollowUp;

        AssertMeasured("59702c4724acc81d", string.Join('\n', [guide.About, guide.Topic, .. guide.Rules, .. guide.Examples]));
    }

    /// <summary>What the user reads about the source.</summary>
    [Fact]
    public void The_source_is_shown_to_the_user_as_before()
    {
        var info = EmployeesFile.Source(Tools()).Info;

        Assert.Equal(("employees", "Karyawan", "sistem HR"), (info.Id.Value, info.Label, info.System));
        Assert.Equal(
            "Model mengambil data karyawan dari sistem HR (diperbarui sekali sehari): NIK, departemen, pendidikan, lulusan, kota, umur, masa kerja, alamat, " +
            "ulang tahun. Bisa jumlah, persen, dan rata-rata per departemen, kota, pendidikan, umur, atau masa kerja, juga sebagai grafik pie, batang, atau garis per tahun masuk.",
            info.About);
    }

    private static void AssertMeasured(string fingerprint, string text)
    {
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..fingerprint.Length];
        Assert.True(fingerprint == actual, $"This text is not the measured one any more; its fingerprint is now {actual}:\n{text}");
    }

    private RestToolbox Tools(bool attendanceIsOffered = true) => EmployeesFile.Toolbox(hr: null, _clock, attendanceIsOffered);
}
