namespace PrivateAI.Application.Attendance;

/// <summary>Which days the user asked about by status (the tools' "status" argument).</summary>
internal enum StatusFilter
{
    /// <summary>Hadir.</summary>
    Present,

    /// <summary>Sakit.</summary>
    Sick,

    /// <summary>Cuti.</summary>
    Leave,

    /// <summary>Tidak hadir: Sakit and Cuti.</summary>
    NotPresent,
}

internal static class StatusFilterExtensions
{
    /// <summary>True when a day with <paramref name="status"/> is one the filter asks about.</summary>
    public static bool Includes(this StatusFilter filter, AttendanceStatus status) => filter switch
    {
        StatusFilter.Present => status == AttendanceStatus.Present,
        StatusFilter.Sick => status == AttendanceStatus.Sick,
        StatusFilter.Leave => status == AttendanceStatus.Leave,
        StatusFilter.NotPresent => status is AttendanceStatus.Sick or AttendanceStatus.Leave,
        _ => throw new ArgumentOutOfRangeException(nameof(filter), filter, "Unknown status filter."),
    };

    /// <summary>The statuses as the HR system writes them, for the model: "Sakit or Cuti (tidak hadir)".</summary>
    public static string Describe(this StatusFilter filter) => filter switch
    {
        StatusFilter.Present => "Hadir",
        StatusFilter.Sick => "Sakit",
        StatusFilter.Leave => "Cuti",
        StatusFilter.NotPresent => "Sakit or Cuti (tidak hadir)",
        _ => throw new ArgumentOutOfRangeException(nameof(filter), filter, "Unknown status filter."),
    };
}
