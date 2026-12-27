using System.Text.RegularExpressions;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Attendance;

/// <summary>
/// What a question about attendance may ask about the employee of a day: the names of those arguments, and how the
/// users' words for them are read.
/// </summary>
internal static partial class EmployeeParts
{
    public const string CityArgument = "kota";
    public const string EducationLevelArgument = "pendidikan";
    public const string EducationArgument = "lulusan";
    public const string AgeArgument = "umur";
    public const string ServiceArgument = "masa_kerja";

    /// <summary>Ages are counted in groups of this many years: per single year, most bars would hold one person or none.</summary>
    public const int AgeGroupYears = 10;

    // Whole words of a request, never of a name. Measured with llama3.1:8b for "saya mau data employeenya nik,nama" (2 of 2):
    // karyawan = "nik,nama" and karyawan = "saya mau data employeenya", so nobody was found.
    private static readonly HashSet<string> RequestWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "nik", "nama", "name", "data", "karyawan", "karyawannya", "pegawai", "employee", "employees", "employeenya",
        "dept", "departemen", "department", "semua", "all", "daftar", "list",
    };

    /// <summary>Education levels from lowest to highest, so counts and charts read in that order; other levels follow by name.</summary>
    public static IReadOnlyList<string> EducationLadder { get; } = ["SD", "SMP", "SMA", "SMK", "MA", "D1", "D2", "D3", "D4", "S1", "S2", "S3"];

    /// <summary>Words that ask for every employee: a filter with one of them asks for nobody in particular.</summary>
    public static IReadOnlyCollection<string> EveryEmployee { get; } =
        ["semua karyawan", "seluruh karyawan", "karyawan", "pegawai", "employee", "employees"];

    /// <summary>
    /// An employee asked for with digits is an employee number, matched whole ("K-002", "k002"; digits alone when they
    /// are all of its digits, "002"); otherwise (part of) a name.
    /// </summary>
    public static bool IsEmployee(string employeeNumber, string name, string asked) => QueryText.IsCodeOrName(employeeNumber, name, asked);

    /// <summary>A city as the data writes it: "Kota Bekasi" is Bekasi.</summary>
    public static string CleanCity(string city) => CityPrefix().Replace(city, string.Empty);

    /// <summary>A name holding a word of the request ("nik,nama", "saya mau data employeenya") names nobody.</summary>
    public static bool IsRequest(string value) =>
        !value.Any(char.IsAsciiDigit) && Word().Matches(value).Any(word => RequestWords.Contains(word.Value));

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    [GeneratedRegex(@"^kota\s+", RegexOptions.IgnoreCase)]
    private static partial Regex CityPrefix();
}
