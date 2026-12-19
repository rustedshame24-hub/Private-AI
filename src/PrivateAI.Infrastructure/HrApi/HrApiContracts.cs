using System.Text.Json.Serialization;

namespace PrivateAI.Infrastructure.HrApi;

// JSON shape of the HR system's GET api/attendance. Only the fields Private AI uses are declared;
// System.Text.Json ignores the rest. Dates are yyyy-MM-dd and times HH:mm, as text.

/// <summary>Body of GET api/attendance.</summary>
internal sealed record HrAttendanceList(
    [property: JsonPropertyName("records")] IReadOnlyList<HrAttendanceRecord?>? Records);

/// <summary>
/// One employee in the body of GET api/employees (a JSON list). tglLahir and tglMasuk are yyyy-MM-dd; every field after
/// dept may be null or missing.
/// </summary>
internal sealed record HrEmployee(
    [property: JsonPropertyName("nik")] string? Nik,
    [property: JsonPropertyName("nama")] string? Nama,
    [property: JsonPropertyName("dept")] string? Dept,
    [property: JsonPropertyName("lulusan")] string? Lulusan,
    [property: JsonPropertyName("tglMasuk")] string? TglMasuk,
    [property: JsonPropertyName("alamat")] string? Alamat,
    [property: JsonPropertyName("tglLahir")] string? TglLahir = null,
    [property: JsonPropertyName("kota")] string? Kota = null,
    [property: JsonPropertyName("pendidikan")] string? Pendidikan = null);

/// <summary>One employee's day. "nik" is the company's employee number; times are null when not recorded.</summary>
internal sealed record HrAttendanceRecord(
    [property: JsonPropertyName("nik")] string? Nik,
    [property: JsonPropertyName("nama")] string? Nama,
    [property: JsonPropertyName("dept")] string? Dept,
    [property: JsonPropertyName("tgl")] string? Tgl,
    [property: JsonPropertyName("in")] string? In,
    [property: JsonPropertyName("out")] string? Out,
    [property: JsonPropertyName("status")] string? Status);
