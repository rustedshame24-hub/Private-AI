using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Attendance;

namespace PrivateAI.Sources.Employees;

/// <summary>Employee data ("Karyawan"): the HR system's employees, through <see cref="EmployeeToolbox"/>.</summary>
public sealed class EmployeesSource(EmployeeToolbox toolbox) : IAnswerSource
{
    public AnswerSourceInfo Info { get; } = new(
        BuiltInSources.Employees,
        "Karyawan",
        About: "Model mengambil data karyawan dari sistem HR (diperbarui sekali sehari): NIK, departemen, pendidikan, lulusan, kota, umur, masa kerja, alamat, ulang tahun. Bisa jumlah, persen, dan rata-rata per departemen, kota, pendidikan, umur, atau masa kerja, juga sebagai grafik pie atau batang.",
        System: HrToolParts.SystemName);

    public PickerGuide Guide { get; } = new(
        Order: 20,
        Name: "karyawan",
        Description: "the employees in the HR system: name, employee number (NIK), department, education (pendidikan, lulusan), city, address, age, birthday, join date and years of service; and lists, summaries, counts, averages and charts of employees.",
        Rules:
        [
            new(30, "How many employees there are, by any property (department, city, education, age, years of service, or one the data may not have), is karyawan; how many were present, absent or late is absensi.", BuiltInSources.Attendance),
            new(50, "\"masuk\" with a year, or \"terakhir masuk\" and \"pertama masuk\", is the day an employee joined: karyawan. \"masuk\" on a day or date is attendance: absensi.", BuiltInSources.Attendance),
        ],
        Examples:
        [
            new(20, "\"berapa orang lulusan SMK di bagian QC?\" -> karyawan"),
            new(21, "\"daftar karyawan yang tinggal di Bandung\" -> karyawan"),
            new(22, "\"siapa yang berulang tahun bulan ini?\" -> karyawan"),
            new(23, "\"rekap karyawan per kota dalam bentuk grafik\" -> karyawan"),
            new(60, "previous answer source karyawan, \"yang di QC saja\" -> karyawan"),
        ]);

    public SourceCapability Capability { get; } = new(
        Order: 30,
        Text: "Employees (karyawan): employee number (NIK), department, education, city, age, birthday, join date and years of service, and counts and averages.",
        Charts: "employees");

    public Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken) =>
        Task.FromResult<SourceAnswer>(new ToolAnswer(toolbox));
}
