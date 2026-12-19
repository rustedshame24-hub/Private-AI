using System.Globalization;

namespace MockHrApi;

/// <summary>An employee as the HR system knows them. "nik" is the company's employee number, not the national ID.</summary>
internal sealed record Employee(string Nik, string Nama, string Dept);

/// <summary>One employee's day. Status is "Hadir" (present), "Sakit" (sick) or "Cuti" (leave).</summary>
internal sealed record AttendanceRecord(Employee Employee, DateOnly Tgl, TimeOnly? In, TimeOnly? Out, string Status)
{
    public const string Present = "Hadir";
    public const string Sick = "Sakit";
    public const string Leave = "Cuti";

    public static readonly string[] Statuses = [Present, Sick, Leave];

    /// <summary>The JSON shape of the HR API: dates as yyyy-MM-dd, times as HH:mm, missing times as null.</summary>
    public AttendanceRecordJson ToJson() => new(
        Employee.Nik,
        Employee.Nama,
        Employee.Dept,
        Tgl.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        In?.ToString("HH:mm", CultureInfo.InvariantCulture),
        Out?.ToString("HH:mm", CultureInfo.InvariantCulture),
        Status);
}

internal sealed record AttendanceRecordJson(string Nik, string Nama, string Dept, string Tgl, string? In, string? Out, string Status);

/// <summary>Body of GET /api/attendance.</summary>
internal sealed record AttendanceListJson(int Total, IReadOnlyList<AttendanceRecordJson> Records);
