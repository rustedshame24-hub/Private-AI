using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// The answer source and the follow-ups of the attendance file against <see cref="AttendanceSource"/> and
/// <see cref="AttendanceToolbox"/>: what the user and the picker read, and what a rewritten question may not lose or add.
/// </summary>
public sealed class AttendanceSourceFromFileTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    private readonly AttendanceToolbox _code = AttendanceTools.Empty(new FixedTimeProvider(new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));
    private readonly RestToolbox _file;

    public AttendanceSourceFromFileTests()
    {
        var clock = new FixedTimeProvider(new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        _file = new RestToolbox(AttendanceFile.Definition, AttendanceFile.Connection(new FakeAttendanceFeed(), new FakeEmployeeFeed(), clock), [AttendanceFile.Id], clock);
    }

    [Fact]
    public void The_user_and_the_picker_read_the_same()
    {
        var (code, file) = (new AttendanceSource(_code), AttendanceFile.Source(_file));

        Assert.Equal(code.Info, file.Info);
        Assert.Equal(code.Capability, file.Capability);
        Assert.Equal((code.Guide.Order, code.Guide.Name, code.Guide.Description), (file.Guide.Order, file.Guide.Name, file.Guide.Description));
        Assert.Equal(Lines(code.Guide.Rules), Lines(file.Guide.Rules));

        // The last one is plain chat's until the file takes over; the order of the first two is that of the source.
        Assert.Equal(code.Guide.Examples.Select(line => line.Text), file.Guide.Examples.Select(line => line.Text).SkipLast(1));
        Assert.Equal((70, "previous answer source absensi, \"oke makasih\" -> biasa"), (file.Guide.Examples[^1].Order, file.Guide.Examples[^1].Text));
    }

    [Fact]
    public void A_follow_up_is_rewritten_with_the_same_words()
    {
        Assert.Equal((_code.FollowUp.About, _code.FollowUp.Topic), (_file.FollowUp.About, _file.FollowUp.Topic));
        Assert.Equal(_code.FollowUp.Rules, _file.FollowUp.Rules);
        Assert.Equal(_code.FollowUp.Examples, _file.FollowUp.Examples);
    }

    /// <summary>Every message with every rewrite after every earlier question.</summary>
    [Fact]
    public void Every_rewrite_has_the_same_problems()
    {
        string[] texts =
        [
            "absensi K-002 minggu lalu", "absensi 0098383 tanggal 1 sampai 5 Desember", "siapa yang cuti tanggal 10 sampai 11 Desember?", "siapa yang cuti K-002 tanggal 10 sampai 11 Desember?",
            "kalau bulan lalu?", "kalau K-003?", "yang tidak hadir saja", "maksudnya yang sakit atau cuti", "pie absensi per departemen yang tidak hadir Maret 2025",
            "bikin pie absensi per departemen Maret 2025", "buatkan grafiknya", "bagaimana dengan Gudang?", "absensi departemen Gudang 3 Maret 2025", "siapa yang paling sering telat bulan ini?",
            "berapa orang tidak masuk tiap hari bulan ini?", "who was late last week?", "who was late last week for K-001?", "semua karyawan yang terlambat November 2026", "oke makasih",
            "bisa bikin grafik apa saja?", "persen hadir per departemen bulan lalu", "persen HADIR per departemen bulan lalu untuk 0098383", "Yang Terlambat?", "",
        ];

        var problems = 0;
        foreach (var message in texts)
        {
            foreach (var rewritten in texts)
            {
                foreach (var earlier in texts)
                {
                    var rewrite = new FollowUpRewrite(message, rewritten, [earlier], Today);
                    var (expected, actual) = (_code.RewriteProblems(rewrite), _file.RewriteProblems(rewrite));
                    Assert.True(expected.SequenceEqual(actual), $"\"{earlier}\" / \"{message}\" -> \"{rewritten}\":\n{string.Join('\n', expected)}\n--- file\n{string.Join('\n', actual)}");
                    problems += actual.Count;
                }
            }
        }

        Assert.True(problems > 1_000, $"Only {problems} problems were found.");
    }

    private static IEnumerable<string> Lines(IEnumerable<PickerLine> lines) => lines.Select(line => $"{line.Order} {line.Text} ({string.Join(", ", line.AlsoNames)})");
}
