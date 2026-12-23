using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.Application.Attendance;
using PrivateAI.Application.Querying;

namespace PrivateAI.Application.Employees;

/// <summary>
/// What can be asked about an employee: the HR system's details (dept, kota, pendidikan, lulusan, alamat, dates) and
/// what the code works out from them (umur, masa kerja, years, the next birthday). A new question about employees is
/// a new entry here, not a new handler; the synonyms are here, not in the model's prompt.
/// </summary>
internal sealed partial class EmployeeFields : FieldCatalog<Employee>
{
    public const string EmployeeArgument = "karyawan";
    public const string DepartmentArgument = "dept";
    public const string CityArgument = "kota";
    public const string EducationLevelArgument = "pendidikan";
    public const string EducationArgument = "lulusan";
    public const string AddressArgument = "alamat";
    public const string AgeArgument = "umur";
    public const string ServiceArgument = "masa_kerja";
    public const string BirthYearArgument = "tahun_lahir";
    public const string JoinYearArgument = "tahun_masuk";
    public const string BirthDateArgument = "tanggal_lahir";
    public const string JoinDateArgument = "tanggal_masuk";
    public const string BirthdayArgument = "ulang_tahun";
    public const string WorkAnniversaryArgument = "ulang_tahun_kerja";

    /// <summary>Ages are counted in groups of this many years: per single year, most bars would hold one person or none.</summary>
    public const int AgeGroupYears = 10;

    private const string NotRecorded = "tidak tercatat";

    /// <summary>Education levels from lowest to highest, so counts and charts read in that order; other levels follow by name.</summary>
    public static IReadOnlyList<string> EducationLadder { get; } = ["SD", "SMP", "SMA", "SMK", "MA", "D1", "D2", "D3", "D4", "S1", "S2", "S3"];

    // Whole words of a request, never of a name. Measured with llama3.1:8b for "saya mau data employeenya nik,nama" (2 of 2):
    // karyawan = "nik,nama" and karyawan = "saya mau data employeenya", so nobody was found.
    private static readonly HashSet<string> RequestWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "nik", "nama", "name", "data", "karyawan", "karyawannya", "pegawai", "employee", "employees", "employeenya",
        "dept", "departemen", "department", "semua", "all", "daftar", "list",
    };

    private static readonly HashSet<string> AttendanceWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "absensi", "absensinya", "absen", "kehadiran", "kehadirannya", "attendance", "presensi",
    };

    private static readonly string[] AgeSuperlatives = ["tertua", "termuda", "paling tua", "paling muda", "oldest", "youngest"];
    private static readonly string[] ServiceSuperlatives =
        ["terlama", "terbaru", "paling lama", "paling baru", "senior", "junior", "longest", "newest", "terakhir"];

    public static EmployeeFields Instance { get; } = new();

    private EmployeeFields()
    {
        EmployeeField = new TextField<Employee>(EmployeeArgument, "karyawan", ["nik", "nama", "name", "nama karyawan", "employee", "pegawai"],
            employee => employee.Name, IsEmployee, splitValues: true, ignores: IsRequest);
        AgeField = new NumberField<Employee>(AgeArgument, "umur", ["usia", "age", "kelompok umur", "kelompok usia", "umurnya", "usianya"],
            (employee, context) => Years(employee.BirthDate, context), "tahun", AgeGroupYears,
            explain: context => string.Create(CultureInfo.InvariantCulture, $"whole years on {context.Today:yyyy-MM-dd}, in groups of {AgeGroupYears} years"),
            largerIsOlder: true);
        ServiceField = new NumberField<Employee>(ServiceArgument, "masa kerja",
            ["lama kerja", "lama bekerja", "masa bakti", "masa dinas", "service", "years of service", "pengalaman kerja", "masa kerjanya"],
            (employee, context) => Years(employee.JoinDate, context), "tahun", firstGroup: 0,
            explain: context => string.Create(CultureInfo.InvariantCulture, $"whole years since the join date, on {context.Today:yyyy-MM-dd}"),
            largerIsOlder: true);
        Fields =
        [
            EmployeeField,
            new CategoryField<Employee>(DepartmentArgument, "departemen",
                ["departemen", "department", "departement", "divisi", "bagian", "unit"], employee => employee.Department),
            new CategoryField<Employee>(CityArgument, "kota", ["city", "domisili", "tempat tinggal", "tinggal"], employee => employee.City,
                clean: CleanCity),
            new CategoryField<Employee>(EducationLevelArgument, "pendidikan",
                ["jenjang", "jenjang pendidikan", "tingkat pendidikan", "pendidikan terakhir", "education", "ijazah"],
                employee => employee.EducationLevel, EducationLadder),
            new TextField<Employee>(EducationArgument, "lulusan",
                ["almamater", "kampus", "universitas", "sekolah", "jurusan", "graduate"], employee => employee.Education, ignores: IsOnlyRequest),
            new TextField<Employee>(AddressArgument, "alamat", ["address", "jalan", "rumah"], employee => employee.Address, ignores: IsOnlyRequest),
            AgeField,
            ServiceField,
            new NumberField<Employee>(BirthYearArgument, "tahun lahir", ["kelahiran", "birth year", "lahir tahun"],
                (employee, _) => employee.BirthDate?.Year, string.Empty),
            new NumberField<Employee>(JoinYearArgument, "tahun masuk", ["tahun bergabung", "angkatan", "join year", "masuk tahun"],
                (employee, _) => employee.JoinDate?.Year, string.Empty),
            new DateField<Employee>(BirthDateArgument, "tanggal lahir", ["tgl lahir", "birth date", "lahir"], employee => employee.BirthDate),
            new DateField<Employee>(JoinDateArgument, "tanggal masuk",
                ["tgl masuk", "masuk kerja", "join date", "tanggal bergabung", "masuk"], employee => employee.JoinDate),
            new AnniversaryField<Employee>(BirthdayArgument, "ulang tahun", ["ultah", "birthday", "ulangtahun", "hari lahir"],
                employee => employee.BirthDate, "ke-{0}"),
            new AnniversaryField<Employee>(WorkAnniversaryArgument, "ulang tahun kerja",
                ["anniversary", "work anniversary", "ulang tahun masuk", "hari jadi kerja"],
                employee => employee.JoinDate, "genap {0} tahun bekerja"),
        ];
    }

    public override IReadOnlyList<Field<Employee>> Fields { get; }

    public override string Noun => "karyawan";

    public override (string Singular, string Plural) Items => ("employee", "employees");

    public override string Source => "the HR system";

    // Measured with qwen3:8b (2 of 2 at every temperature): with the employee number unlabelled, "saya mau data
    // employeenya nik,nama" read NIK as the national ID number, which the data has not, and got "tidak ditemukan".
    public override string ListNote => " (NIK is the company's employee number)";

    public override IComparer<Employee> DefaultOrder { get; } =
        Comparer<Employee>.Create((left, right) => string.CompareOrdinal(left.EmployeeNumber, right.EmployeeNumber));

    public override Field<Employee>? ItemField => EmployeeField;

    private TextField<Employee> EmployeeField { get; }

    private NumberField<Employee> AgeField { get; }

    private NumberField<Employee> ServiceField { get; }

    public override string Name(Employee item) => item.Name;

    public override string Identify(Employee item) => $"{item.Name}, NIK {item.EmployeeNumber}";

    /// <summary>
    /// "Budi Santoso (NIK K-001), Produksi; masa kerja 8 tahun (masuk kerja 2018-03-05); umur 38 tahun (lahir 1988-12-19);
    /// pendidikan S1; lulusan ...; kota Bekasi; alamat ...". The years the code worked out come first, before the dates.
    /// </summary>
    public override string Line(Employee item, QueryContext context)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);

        var service = Years(item.JoinDate, context) is { } years
            ? string.Create(CultureInfo.InvariantCulture, $"masa kerja {years} tahun (masuk kerja {item.JoinDate:yyyy-MM-dd})")
            : $"masuk kerja {Date(item.JoinDate)}";
        var age = Years(item.BirthDate, context) is { } old
            ? string.Create(CultureInfo.InvariantCulture, $"umur {old} tahun (lahir {item.BirthDate:yyyy-MM-dd})")
            : $"lahir {Date(item.BirthDate)}";
        return $"{item.Name} (NIK {item.EmployeeNumber}), {item.Department}; {service}; {age}; pendidikan {item.EducationLevel ?? NotRecorded}; " +
               $"lulusan {item.Education ?? NotRecorded}; kota {item.City ?? NotRecorded}; alamat {item.Address ?? NotRecorded}";
    }

    /// <summary>"tertua" and "termuda" are about umur; "terlama", "terbaru", "senior" about masa kerja.</summary>
    public override Field<Employee>? FieldOfSuperlative(string words) =>
        SortWords.HasAny(QueryText.Words(words), AgeSuperlatives) ? AgeField
        : SortWords.HasAny(QueryText.Words(words), ServiceSuperlatives) ? ServiceField
        : null;

    /// <summary>Whole years from <paramref name="start"/> to today; null when not recorded or still to come.</summary>
    private static int? Years(DateOnly? start, QueryContext context) =>
        start is { } date && date <= context.Today ? EmployeeYears.Between(date, context.Today) : null;

    private static string Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? NotRecorded;

    /// <summary>
    /// An employee asked for with digits is an employee number, matched whole ("K-002", "k002"; digits alone when they
    /// are all of its digits, "002"); otherwise (part of) a name.
    /// </summary>
    public static bool IsEmployee(string employeeNumber, string name, string asked)
    {
        ArgumentNullException.ThrowIfNull(asked);

        var key = QueryText.Key(asked);
        if (!asked.Any(char.IsAsciiDigit))
        {
            return QueryText.Key(name).Contains(key, StringComparison.Ordinal);
        }

        var number = QueryText.Key(employeeNumber);
        return number == key || (key.All(char.IsAsciiDigit) && string.Concat(number.Where(char.IsAsciiDigit)) == key);
    }

    /// <summary>A city as the data writes it: "Kota Bekasi" is Bekasi.</summary>
    public static string CleanCity(string city) => CityPrefix().Replace(city, string.Empty);

    /// <summary>A name holding a word of the request ("nik,nama", "saya mau data employeenya") names nobody.</summary>
    public static bool IsRequest(string value) =>
        !value.Any(char.IsAsciiDigit) && Word().Matches(value).Any(word => RequestWords.Contains(word.Value));

    private static bool IsEmployee(Employee employee, string asked) => IsEmployee(employee.EmployeeNumber, employee.Name, asked);

    /// <summary>
    /// Free text made only of words of the request or of attendance: "data karyawan K-002 dan absensinya" sent
    /// alamat = "absensi" (measured with qwen3:8b, 2 of 2), and attendance is another answer source.
    /// </summary>
    private static bool IsOnlyRequest(string value) =>
        Word().Matches(value) is { Count: > 0 } words && words.All(word => RequestWords.Contains(word.Value) || AttendanceWords.Contains(word.Value));

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    [GeneratedRegex(@"^kota\s+", RegexOptions.IgnoreCase)]
    private static partial Regex CityPrefix();
}
