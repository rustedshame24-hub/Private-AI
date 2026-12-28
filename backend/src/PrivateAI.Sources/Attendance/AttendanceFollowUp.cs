using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Attendance;

/// <summary>
/// How a follow-up about attendance becomes a question that stands on its own: the rules and examples the model gets, and
/// what its rewrite must keep. With the chat's own lines the instructions are exactly the text every quality run measured.
/// </summary>
internal static partial class AttendanceFollowUp
{
    // The examples use values that are not in the data (K-123, Logistik, March 2025): measured, a small model copies
    // examples, and a copied value then shows in the quality test instead of passing unnoticed.
    public static readonly FollowUpGuide Guide = new("employee attendance", "attendance")
    {
        Rules =
        [
            "A question that asks who (siapa) or is about everyone (semua karyawan) stays about everyone: never add an employee or an employee number to it.",
            "Otherwise, who (an employee, an employee number or a department) and when (dates or a period) are separate. If the last message does not say who, add who from the earlier messages. If it does not say when, add when from the earlier messages.",
            "What the last message says itself is kept: a new name, department, month or date replaces the earlier one, and what it asks to count (tidak hadir, sakit, cuti, terlambat) stays in.",
        ],
        Examples =
        [
            "\"absensi K-123 minggu lalu\" / \"buatkan grafiknya\" -> \"buatkan grafik absensi K-123 minggu lalu\"",
            "\"data absensi K-123 Maret 2025\" / \"diagram lingkaran bulan Mei 2025 dong\" -> \"diagram lingkaran absensi K-123 bulan Mei 2025 dong\"",
            "\"absensi departemen Logistik 3 Maret 2025\" / \"bagaimana dengan Keuangan?\" -> \"bagaimana absensi departemen Keuangan 3 Maret 2025?\"",
            "\"pie absensi per departemen Maret 2025\" / \"maksudnya yang tidak hadir\" -> \"pie absensi per departemen yang tidak hadir Maret 2025\"",
            "\"data absensi K-123 Maret 2025\" / \"siapa yang terlambat tanggal 4 Maret 2025?\" -> \"siapa yang terlambat tanggal 4 Maret 2025?\"",
            "\"data absensi K-123 Maret 2025\" / \"oke makasih\" -> \"oke makasih\"",
            "\"data absensi K-123 Maret 2025\" / \"bisa bikin grafik apa saja?\" -> \"bisa bikin grafik apa saja?\"",
        ],
    };

    /// <summary>What the rewrite lost or made up; attendance is about days that have been.</summary>
    public static IReadOnlyList<RewriteProblem> Problems(FollowUpRewrite rewrite)
    {
        ArgumentNullException.ThrowIfNull(rewrite);

        return [.. FollowUpCheck.Problems(rewrite, past: true), .. LostStatuses(rewrite), .. EmployeesAddedToWho(rewrite)];
    }

    /// <summary>
    /// What the user asks to count. Measured once: "mksdnya per status kehadiran perdepartment yng tidak hadir" came back
    /// without "tidak hadir", so the chart counted the wrong days.
    /// </summary>
    private static IEnumerable<RewriteProblem> LostStatuses(FollowUpRewrite rewrite)
    {
        var kept = Status().Matches(rewrite.Rewritten).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Status().Matches(rewrite.Message).Select(match => match.Value).Where(status => !kept.Contains(status)).Select(FollowUpCheck.Lost);
    }

    /// <summary>
    /// "siapa" asks about everyone, so an employee number from an earlier message must not be added. Measured with
    /// qwen3:8b (2 of 2): "siapa yang cuti tanggal 10 sampai 11 Desember" got K-002, and Dewi, who was on leave,
    /// was missed. A department or dates may still be added.
    /// </summary>
    private static IEnumerable<RewriteProblem> EmployeesAddedToWho(FollowUpRewrite rewrite)
    {
        if (!Who().IsMatch(rewrite.Message))
        {
            return [];
        }

        var written = EmployeeNumber().Matches(rewrite.Message).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return EmployeeNumber().Matches(rewrite.Rewritten)
            .Select(match => match.Value)
            .Where(number => !written.Contains(number))
            .Select(number => new RewriteProblem(RewriteProblemKind.AddedCondition,
                $"it adds the employee number \"{number}\" to a question about who: such a question is about everyone"));
    }

    [GeneratedRegex(@"\b(siapa|who)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Who();

    // Letters and digits (K-002) or five digits or more (0098383); dates have at most four digits in a row.
    [GeneratedRegex(@"\b[a-z]+-?\d+\b|\b\d{5,}\b", RegexOptions.IgnoreCase)]
    private static partial Regex EmployeeNumber();

    // "tidak hadir" before "hadir", so that it is read as one.
    [GeneratedRegex(@"\b(tidak hadir|tidak masuk|hadir|sakit|cuti|terlambat|telat)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Status();
}
