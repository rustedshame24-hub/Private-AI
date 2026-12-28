using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using Staff = PrivateAI.UnitTests.Application.Attendance.Employees;

namespace PrivateAI.UnitTests.Application.Employees;

/// <summary>
/// The employee tools of customers/demo/connectors/employees.json, run over the six
/// fictional employees of the dummy HR system on Sunday 20 December 2026. The scenarios (A–I) are those of
/// docs/arsitektur/03-hasil-ukur.md ("Query karyawan"): the code filters, sorts, counts and works out every age, year and
/// percentage, so a small model only copies them.
/// </summary>
public sealed partial class EmployeeToolboxTests
{
    // Midday UTC, so the local date is 2026-12-20 in every time zone from UTC-11 to UTC+11.
    private static readonly DateTimeOffset Sunday = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeEmployeeFeed _hr = new();
    private readonly FixedTimeProvider _clock = new(Sunday);
    private RestToolbox? _toolbox;

    public EmployeeToolboxTests() => _hr.Employees.AddRange(Staff.All);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RestToolbox Toolbox => _toolbox ??= EmployeesFile.Toolbox(_hr, _clock);

    // --- What the model is offered ---

    [Fact]
    public void Two_employee_tools_and_a_help_tool_are_offered_with_every_argument_optional()
    {
        var tools = Toolbox.Tools;

        Assert.Equal([EmployeesFile.ListTool, EmployeesFile.CountTool, EmployeesFile.HelpTool], tools.Select(tool => tool.Name));
        string[] filters =
            ["karyawan", "dept", "kota", "pendidikan", "lulusan", "alamat", "umur", "masa_kerja", "tahun_lahir", "tahun_masuk", "ulang_tahun", "ulang_tahun_kerja"];
        Assert.Equal([.. filters, "urut", "teratas"], tools[0].Parameters.Select(parameter => parameter.Name));
        Assert.Equal(["per", "hitung", "jenis", .. filters], tools[1].Parameters.Select(parameter => parameter.Name));
        Assert.Empty(tools[2].Parameters);
        Assert.All(tools.SelectMany(tool => tool.Parameters), parameter => Assert.False(parameter.Required));
    }

    [Fact]
    public void Parameter_descriptions_give_no_sample_values_the_model_could_copy()
    {
        Assert.All(Toolbox.Tools.SelectMany(tool => tool.Parameters), parameter => Assert.DoesNotMatch(@"\d|e\.g\.", parameter.Description));
    }

    [Fact]
    public void Room_is_kept_for_every_employee_the_model_may_be_shown()
    {
        var more = EmployeesFile.Toolbox(_hr, _clock, listed: 2 * EmployeesFile.Definition.Catalog.Limits.Rows);

        Assert.True(more.ReservedTokens > Toolbox.ReservedTokens);
    }

    [Theory]
    [InlineData("\"siapa saja karyawan Gudang?\" -> data_karyawan(dept=\"Gudang\")")]
    [InlineData("\"karyawan selain Produksi\" -> data_karyawan(dept=\"bukan Produksi\")")]
    [InlineData("\"siapa yang paling lama bekerja?\" -> data_karyawan(urut=\"masa kerja terlama\", teratas=\"1\")")]
    [InlineData("\"siapa yang ulang tahun bulan ini?\" -> data_karyawan(ulang_tahun=\"bulan ini\")")]
    [InlineData("\"pendidikan per departemen\" -> jumlah_karyawan(per=\"dept, pendidikan\")")]
    [InlineData("\"rata-rata masa kerja per departemen\" -> jumlah_karyawan(per=\"dept\", hitung=\"rata-rata masa kerja\")")]
    [InlineData("\"bikin chart bedasarkan umur\" -> jumlah_karyawan(per=\"umur\", jenis=\"bar\")")]
    [InlineData("\"data karyawan apa saja yang bisa ditanyakan?\" -> bantuan_karyawan()")]
    public void The_model_is_shown_how_to_ask_by_example(string example) =>
        Assert.Contains(example, Toolbox.Instructions(new DateOnly(2026, 12, 20)), StringComparison.Ordinal);

    [Fact]
    public void The_model_copies_values_and_greetings_go_to_no_tool()
    {
        var instructions = Toolbox.Instructions(new DateOnly(2026, 12, 20));

        Assert.Contains("Copy every value exactly as the user wrote it", instructions, StringComparison.Ordinal);
        Assert.Contains("reply briefly without calling a tool", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("absensi", instructions, StringComparison.Ordinal);
    }

    // --- A. Simple lists ---

    [Fact]
    public async Task A1_every_employee_is_listed_with_the_meaning_of_NIK()
    {
        var result = await ListAsync();

        Assert.Equal(6, result.RecordCount);
        Assert.StartsWith("The HR system lists 6 employees (NIK is the company's employee number):", result.Content, StringComparison.Ordinal);
        Assert.Equal(["Budi Santoso", "Siti Aminah", "Andi Wijaya", "Dewi Kartika", "Agus Setiawan", "Rina Marlina"], Listed(result));
        Assert.Equal(1, _hr.Fetches);
    }

    [Theory]
    [InlineData("K-002")]
    [InlineData("k002")]
    [InlineData("002")]
    [InlineData("siti")]
    public async Task A2_an_employee_is_found_by_number_or_name_with_every_detail(string employee)
    {
        var result = await ListAsync(("karyawan", employee));

        Assert.Equal(["Siti Aminah"], Listed(result));
        Assert.Contains(
            "- Siti Aminah (NIK K-002), Produksi; masa kerja 6 tahun (masuk kerja 2020-07-13); umur 31 tahun (lahir 1995-07-03); pendidikan D3; " +
            "lulusan D3 Teknik Kimia, Politeknik Negeri Bandung; kota Cikarang; alamat Jl. Melati Raya No. 8, Cikarang",
            result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("dept", "Gudang", new[] { "Agus Setiawan", "Rina Marlina" })]
    [InlineData("dept", "gudang", new[] { "Agus Setiawan", "Rina Marlina" })]
    [InlineData("dept", "QC", new[] { "Andi Wijaya", "Dewi Kartika" })]
    [InlineData("pendidikan", "s1", new[] { "Budi Santoso", "Andi Wijaya", "Dewi Kartika" })]
    [InlineData("pendidikan", "S-1", new[] { "Budi Santoso", "Andi Wijaya", "Dewi Kartika" })]
    [InlineData("kota", "Karawang", new[] { "Dewi Kartika" })]
    [InlineData("kota", "Kota Karawang", new[] { "Dewi Kartika" })]
    [InlineData("lulusan", "ITB", new[] { "Andi Wijaya" })]
    [InlineData("lulusan", "teknik", new[] { "Budi Santoso", "Siti Aminah", "Agus Setiawan" })]
    [InlineData("alamat", "Perum Griya Asri", new[] { "Andi Wijaya" })]
    public async Task A3_to_A7_and_I2_a_filter_finds_its_values_written_any_way(string argument, string value, string[] names) =>
        Assert.Equal(names, Listed(await ListAsync((argument, value))));

    [Theory]
    [InlineData("karyawan", "karyawan")]
    [InlineData("karyawan", "nik,nama")]
    [InlineData("karyawan", "saya mau data employeenya")]
    [InlineData("dept", "departemen")]
    [InlineData("dept", "semua")]
    [InlineData("kota", "per kota")]
    [InlineData("tahun_masuk", "tanggal masuk")]
    [InlineData("lulusan", "lulusan")]
    [InlineData("alamat", "alamat")]
    public async Task Made_up_values_and_words_of_the_request_list_every_employee(string argument, string value)
    {
        var result = await ListAsync((argument, value));

        Assert.Equal(6, result.RecordCount);
    }

    [Fact]
    public async Task An_address_given_as_the_city_is_read_as_the_address()
    {
        var result = await ListAsync(("kota", "Perum Griya Asri"));

        Assert.Equal(["Andi Wijaya"], Listed(result));
        Assert.Contains("'Perum Griya Asri' is in alamat, so it was read as alamat, not as kota.", result.Content, StringComparison.Ordinal);
    }

    /// <summary>
    /// "kalau Gudang saja?" after a question about who lives in Bekasi: the model asks for the city Gudang
    /// (measured with llama3.1:8b, 4 of 6 conversations), at times with the department as well.
    /// </summary>
    [Theory]
    [InlineData("Gudang", "", new[] { "Agus Setiawan", "Rina Marlina" })]
    [InlineData("Gudang", "Gudang", new[] { "Agus Setiawan", "Rina Marlina" })]
    [InlineData("bukan Gudang", "", new[] { "Budi Santoso", "Siti Aminah", "Andi Wijaya", "Dewi Kartika" })]
    public async Task A_department_given_as_the_city_is_read_as_the_department(string city, string department, string[] names)
    {
        var result = await ListAsync(("kota", city), ("dept", department));

        Assert.Equal(names, Listed(result));
        Assert.Contains($"'{city}' is in departemen, so it was read as dept, not as kota.", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("There is no kota", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_arguments_that_come_down_to_the_same_filter_are_told_as_one()
    {
        var result = await ListAsync(("kota", "Gudang"), ("dept", "Gudang"));

        Assert.Contains("matching departemen Gudang", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("departemen Gudang and departemen Gudang", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_count_per_city_of_a_department_given_as_the_city_counts_that_department()
    {
        var result = await CountAsync(("kota", "Gudang"), ("per", "kota"), ("jenis", "pie"));

        Assert.Equal(["Bekasi", "Cikarang"], result.Chart!.Categories);
        Assert.Equal(2, result.RecordCount);
    }

    [Theory]
    [InlineData("Surabaya", 0)]
    [InlineData("bukan Surabaya", 6)]
    public async Task A_city_that_is_in_no_field_is_still_named_as_unknown(string city, int employees)
    {
        var result = await ListAsync(("kota", city));

        Assert.Equal(employees, result.RecordCount);
        Assert.Contains(
            "There is no kota 'Surabaya'. The kota values in the data are: Bekasi, Cikarang, Karawang.", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("alamat", "absensi")]
    [InlineData("lulusan", "kehadirannya")]
    public async Task Attendance_words_given_as_free_text_are_not_a_filter(string argument, string value)
    {
        var result = await ListAsync(("karyawan", "K-002"), (argument, value));

        Assert.Equal(["Siti Aminah"], Listed(result));
    }

    [Fact]
    public async Task A_chart_without_per_is_drawn_per_the_field_the_question_narrows()
    {
        var result = await CountAsync(("umur", ">30"), ("jenis", "bar"));

        Assert.Equal(["30–39 tahun", "40–49 tahun", "50–59 tahun"], result.Chart!.Categories);
        Assert.Contains("No 'per' was given for the chart, so it is per umur", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("persentase")]
    [InlineData("persen")]
    public async Task A_percentage_is_a_count_as_every_count_has_percentages(string measure)
    {
        var result = await CountAsync(("per", "pendidikan"), ("hitung", measure));

        Assert.True(result.Succeeded);
        Assert.Contains("- S1: 3 karyawan (50%)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_department_given_as_the_employee_is_read_as_the_department()
    {
        var result = await ListAsync(("karyawan", "Gudang"));

        Assert.Equal(["Agus Setiawan", "Rina Marlina"], Listed(result));
        Assert.Contains("'Gudang' is in departemen, so it was read as dept, not as karyawan.", result.Content, StringComparison.Ordinal);
    }

    // --- B. Numbers and combined filters ---

    [Theory]
    [InlineData("umur", ">30", new[] { "Budi Santoso", "Siti Aminah", "Andi Wijaya", "Agus Setiawan" })]
    [InlineData("umur", "diatas 30", new[] { "Budi Santoso", "Siti Aminah", "Andi Wijaya", "Agus Setiawan" })]
    [InlineData("umur", ">=40", new[] { "Andi Wijaya", "Agus Setiawan" })]
    [InlineData("masa_kerja", ">2", new[] { "Budi Santoso", "Siti Aminah", "Andi Wijaya", "Dewi Kartika", "Agus Setiawan", "Rina Marlina" })]
    [InlineData("masa_kerja", "belum 5 tahun", new[] { "Rina Marlina" })]
    [InlineData("tahun_masuk", "2020", new[] { "Siti Aminah" })]
    [InlineData("tahun_masuk", "<2018", new[] { "Andi Wijaya", "Agus Setiawan" })]
    [InlineData("tahun_masuk", "sebelum 2018", new[] { "Andi Wijaya", "Agus Setiawan" })]
    [InlineData("tahun_lahir", "1990-1999", new[] { "Siti Aminah", "Dewi Kartika", "Rina Marlina" })]
    [InlineData("tahun_lahir", "90-an", new[] { "Siti Aminah", "Dewi Kartika", "Rina Marlina" })]
    [InlineData("kota", "Bekasi, Cikarang", new[] { "Budi Santoso", "Siti Aminah", "Andi Wijaya", "Agus Setiawan", "Rina Marlina" })]
    [InlineData("dept", "bukan Produksi", new[] { "Andi Wijaya", "Dewi Kartika", "Agus Setiawan", "Rina Marlina" })]
    public async Task B_numbers_are_compared_and_values_combined_as_the_user_wrote_them(string argument, string value, string[] names) =>
        Assert.Equal(names, Listed(await ListAsync((argument, value))));

    [Fact]
    public async Task B1_the_comparison_the_code_made_is_said()
    {
        var result = await ListAsync(("umur", ">30"));

        Assert.Contains("matching umur 31 tahun or more", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B7_filters_on_several_fields_must_all_match()
    {
        var result = await ListAsync(("pendidikan", "S1"), ("kota", "Bekasi"));

        Assert.Equal(["Budi Santoso", "Andi Wijaya"], Listed(result));
        Assert.Contains("matching pendidikan S1 and kota Bekasi", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B10_nobody_without_a_birth_date_is_said_plainly()
    {
        var result = await ListAsync(("tanggal_lahir", "kosong"));

        Assert.Equal(0, result.RecordCount);
        Assert.Equal("No employee in the HR system matches tanggal lahir not recorded.", result.Content);
    }

    [Fact]
    public async Task An_unreadable_comparison_is_refused_with_the_forms_it_takes()
    {
        var result = await ListAsync(("umur", "tua"));

        Assert.False(result.Succeeded);
        Assert.Contains("'umur' must be a whole number or a comparison", result.Content, StringComparison.Ordinal);
    }

    // --- C. Order and the top few ---

    [Theory]
    [InlineData("masa kerja terlama", "1", new[] { "Agus Setiawan" })]
    [InlineData("terlama", "1", new[] { "Agus Setiawan" })]
    [InlineData("umur termuda", "1", new[] { "Rina Marlina" })]
    [InlineData("termuda", "satu", new[] { "Rina Marlina" })]
    [InlineData("tanggal masuk terbaru", "3", new[] { "Rina Marlina", "Dewi Kartika", "Siti Aminah" })]
    public async Task C_the_oldest_newest_or_longest_serving_are_sorted_by_the_code(string order, string top, string[] names)
    {
        var result = await ListAsync(("urut", order), ("teratas", top));

        Assert.Equal(names, Listed(result));
        Assert.Equal(names.Length, result.RecordCount);
    }

    [Fact]
    public async Task A_comparison_given_in_the_order_filters_too()
    {
        var result = await ListAsync(("urut", "masa kerja >5"));

        Assert.Equal(["Siti Aminah", "Budi Santoso", "Andi Wijaya", "Agus Setiawan"], Listed(result));
        Assert.Contains("All 4 of them match the question: Siti Aminah, Budi Santoso, Andi Wijaya, Agus Setiawan.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task C1_the_order_and_the_cut_are_said()
    {
        var result = await ListAsync(("urut", "masa kerja terlama"), ("teratas", "1"));

        Assert.StartsWith(
            "The HR system lists 6 employees (NIK is the company's employee number). Sorted by masa kerja, highest first; only the first is listed:",
            result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task C4_a_department_is_sorted_from_the_oldest()
    {
        var result = await ListAsync(("dept", "Produksi"), ("urut", "umur tertua"));

        Assert.Equal(["Budi Santoso", "Siti Aminah"], Listed(result));
    }

    // --- D. Counts per one field ---

    [Fact]
    public async Task D1_employees_are_counted_per_year_of_service_and_the_empty_years_are_said_once()
    {
        var result = await CountAsync(("per", "masa kerja"));

        Assert.Equal(6, result.RecordCount);
        Assert.StartsWith("Employees per masa kerja (whole years since the join date, on 2026-12-20), 6 in total:", result.Content, StringComparison.Ordinal);
        Assert.Contains("- 4 tahun: 1 karyawan (17%): Rina Marlina, NIK K-006", result.Content, StringComparison.Ordinal);
        Assert.Contains("- 11 tahun: 1 karyawan (16%): Agus Setiawan, NIK K-005", result.Content, StringComparison.Ordinal);
        Assert.Contains(
            "Nobody is in 0 tahun, 1 tahun, 2 tahun, 3 tahun, 7 tahun, 9 tahun (0 karyawan each). The last masa kerja group is 11 tahun.",
            result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task D2_a_department_narrows_the_count()
    {
        var result = await CountAsync(("dept", "Gudang"), ("per", "lama kerja"));

        Assert.Equal(2, result.RecordCount);
        Assert.Contains("matching departemen Gudang, 2 in total:", result.Content, StringComparison.Ordinal);
        Assert.Equal(["4 tahun", "11 tahun"], GroupLabels(result));
    }

    [Theory]
    [InlineData("dept", new[] { "Gudang: 2 karyawan (34%)", "Produksi: 2 karyawan (33%)", "Quality Control: 2 karyawan (33%)" })]
    [InlineData("kota", new[] { "Bekasi: 3 karyawan (50%)", "Cikarang: 2 karyawan (33%)", "Karawang: 1 karyawan (17%)" })]
    [InlineData("pendidikan", new[] { "SMK: 1 karyawan (17%)", "D3: 2 karyawan (33%)", "S1: 3 karyawan (50%)" })]
    [InlineData("umur", new[] { "20–29 tahun: 1 karyawan (17%)", "30–39 tahun: 3 karyawan (50%)", "40–49 tahun: 1 karyawan (17%)", "50–59 tahun: 1 karyawan (16%)" })]
    public async Task D3_to_D7_counts_per_group_come_with_percentages_that_add_up_to_100(string per, string[] lines)
    {
        var result = await CountAsync(("per", per));

        Assert.Equal(lines, GroupLines(result).Select(line => line.Split(": ").Take(2).Aggregate((group, count) => $"{group}: {count}")));
    }

    [Fact]
    public async Task D8_years_without_anyone_joining_are_said_once()
    {
        var result = await CountAsync(("per", "tahun masuk"));

        Assert.Equal(["2015", "2016", "2018", "2020", "2021", "2022"], GroupLabels(result));
        Assert.Contains("Nobody is in 2017, 2019 (0 karyawan each). The last tahun masuk group is 2022.", result.Content, StringComparison.Ordinal);
    }

    // --- E. Two fields and measures ---

    [Fact]
    public async Task E1_each_department_is_split_per_education_level()
    {
        var result = await CountAsync(("per", "dept, pendidikan"));

        Assert.Contains(
            "- Gudang: 2 karyawan (34%); SMK: 1 karyawan (Agus Setiawan, NIK K-005); D3: 1 karyawan (Rina Marlina, NIK K-006)",
            result.Content, StringComparison.Ordinal);
        Assert.Contains("- Quality Control: 2 karyawan (33%); S1: 2 karyawan (Andi Wijaya, NIK K-003; Dewi Kartika, NIK K-004)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task E2_the_average_age_is_worked_out_by_the_code()
    {
        var result = await CountAsync(("hitung", "rata-rata umur"));

        Assert.Equal("Average umur of the 6 employees: 37,8 tahun.", result.Content);
    }

    [Theory]
    [InlineData("rata-rata umur", new[] { "Gudang: average umur 40,5 tahun, ", "Produksi: average umur 34,5 tahun, ", "Quality Control: average umur 38,5 tahun, " })]
    [InlineData("rata-rata masa kerja", new[] { "Gudang: average masa kerja 7,5 tahun, ", "Produksi: average masa kerja 7 tahun, ", "Quality Control: average masa kerja 7,5 tahun, " })]
    public async Task E3_E4_averages_per_department(string measure, string[] starts)
    {
        var lines = GroupLines(await CountAsync(("per", "dept"), ("hitung", measure)));

        Assert.Equal(starts.Length, lines.Count);
        Assert.All(starts.Zip(lines), pair => Assert.StartsWith(pair.First, pair.Second, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_average_per_the_number_it_averages_is_an_average_per_the_other_field()
    {
        var result = await CountAsync(("per", "dept, umur"), ("hitung", "rata-rata umur"));

        Assert.Equal(["Gudang", "Produksi", "Quality Control"], GroupLabels(result));
        Assert.StartsWith("Gudang: average umur 40,5 tahun, ", GroupLines(result)[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task E5_the_oldest_of_each_department_is_named()
    {
        var result = await CountAsync(("per", "dept"), ("hitung", "tertua"));

        Assert.StartsWith("Highest umur per departemen", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Gudang: umur 54 tahun: Agus Setiawan, NIK K-005; 2 karyawan (34%)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Produksi: umur 38 tahun: Budi Santoso, NIK K-001", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Quality Control: umur 47 tahun: Andi Wijaya, NIK K-003", result.Content, StringComparison.Ordinal);
    }

    // --- F. Charts ---

    [Theory]
    [InlineData("umur", new[] { "20–29 tahun", "30–39 tahun", "40–49 tahun", "50–59 tahun" }, new[] { 1, 3, 1, 1 })]
    [InlineData("pendidikan", new[] { "SMK", "D3", "S1" }, new[] { 1, 2, 3 })]
    public async Task F1_F2_a_bar_chart_per_age_or_education_is_drawn_when_asked(string per, string[] categories, int[] counts)
    {
        var result = await CountAsync(("per", per), ("jenis", "bar"));

        var chart = Assert.IsType<MessageChart>(result.Chart);
        Assert.Equal(ChartKind.Bar, chart.Kind);
        Assert.Equal(categories, chart.Categories);
        Assert.Equal(counts, Assert.Single(chart.Series).Values);
        Assert.StartsWith($"A bar chart \"Jumlah karyawan per {(per == "umur" ? "umur" : "pendidikan")}\" of the data below was drawn for the user.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task F3_a_pie_per_city_has_one_slice_per_city()
    {
        var chart = (await CountAsync(("per", "kota"), ("jenis", "pie"))).Chart!;

        Assert.Equal(ChartKind.Pie, chart.Kind);
        Assert.Equal(["Bekasi", "Cikarang", "Karawang"], chart.Categories);
    }

    [Fact]
    public async Task F4_bars_per_year_of_service_run_from_0_with_the_empty_years()
    {
        var chart = (await CountAsync(("per", "masa kerja"), ("jenis", "grafik batang"))).Chart!;

        Assert.Equal(12, chart.Categories.Count);
        Assert.Equal("0 tahun", chart.Categories[0]);
        Assert.Equal([0, 0, 0, 0, 1, 1, 1, 0, 1, 0, 1, 1], Assert.Single(chart.Series).Values);
    }

    [Fact]
    public async Task F5_education_per_department_is_drawn_as_stacked_bars()
    {
        var chart = (await CountAsync(("per", "dept, pendidikan"), ("jenis", "bar"))).Chart!;

        Assert.Equal(["Gudang", "Produksi", "Quality Control"], chart.Categories);
        Assert.Equal(["SMK", "D3", "S1"], chart.Series.Select(series => series.Name));
        Assert.Equal([0, 1, 2], chart.Series.Single(series => series.Name == "S1").Values);
    }

    [Fact]
    public async Task F6_a_pie_of_averages_is_drawn_as_rounded_bars_and_the_model_is_told()
    {
        var result = await CountAsync(("per", "dept"), ("hitung", "rata-rata umur"), ("jenis", "pie"));

        Assert.Equal(ChartKind.Bar, result.Chart!.Kind);
        Assert.Equal([41, 35, 39], Assert.Single(result.Chart.Series).Values);
        Assert.Contains("A pie chart shows parts of a whole, not averages or extremes, so a bar chart was drawn.", result.Content, StringComparison.Ordinal);
        Assert.Contains("The bars are rounded to whole numbers", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task F7_six_join_years_still_make_a_pie_and_seven_make_bars()
    {
        Assert.Equal(ChartKind.Pie, (await CountAsync(("per", "tahun masuk"), ("jenis", "pie"))).Chart!.Kind);

        _hr.Employees.Add(Staff.Budi with { EmployeeNumber = "K-007", JoinDate = new DateOnly(2017, 1, 2) });
        _clock.Now = Sunday.AddDays(1);
        var seven = await CountAsync(("per", "tahun masuk"), ("jenis", "pie"));

        Assert.Equal(ChartKind.Bar, seven.Chart!.Kind);
        Assert.Contains("A pie chart would have 7 slices, so a bar chart was drawn.", seven.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("")]
    public async Task Without_a_chart_type_no_chart_is_drawn(string kind) =>
        Assert.Null((await CountAsync(("per", "dept"), ("jenis", kind))).Chart);

    // --- G. Dates and anniversaries ---

    [Fact]
    public async Task G1_nobody_has_a_birthday_today()
    {
        var result = await ListAsync(("ulang_tahun", "hari ini"));

        Assert.Equal("No employee in the HR system matches ulang tahun today (2026-12-20).", result.Content);
    }

    [Fact]
    public async Task G2_birthdays_this_month_are_listed_by_date_with_the_age_turned()
    {
        var result = await ListAsync(("ulang_tahun", "bulan ini"));

        Assert.Equal(["Dewi Kartika", "Budi Santoso", "Rina Marlina"], Listed(result));
        Assert.Contains("; ulang tahun 2026-12-18 (ke-30)", result.Content, StringComparison.Ordinal);
        Assert.Contains("; ulang tahun 2026-12-27 (ke-28)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task G3_birthdays_next_week()
    {
        Assert.Equal(["Rina Marlina"], Listed(await ListAsync(("ulang_tahun", "minggu depan"))));
    }

    [Fact]
    public async Task G4_work_anniversaries_next_month_say_the_years_completed()
    {
        var result = await ListAsync(("ulang_tahun_kerja", "bulan depan"));

        Assert.Equal(["Andi Wijaya"], Listed(result));
        Assert.Contains("ulang tahun kerja 2027-01-11 (genap 11 tahun bekerja)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task G5_who_completes_5_years_next_year()
    {
        Assert.Equal(["Rina Marlina"], Listed(await ListAsync(("ulang_tahun_kerja", "ke-5 tahun depan"))));
    }

    [Fact]
    public async Task A_period_longer_than_a_year_is_refused()
    {
        var result = await ListAsync(("ulang_tahun", "2026-01-01 sampai 2027-12-31"));

        Assert.False(result.Succeeded);
        Assert.Contains("at most 366 days", result.Content, StringComparison.Ordinal);
    }

    // --- I. Edge cases and the HR system ---

    [Fact]
    public async Task I1_a_department_that_does_not_exist_is_named_with_the_departments_there_are()
    {
        var result = await ListAsync(("dept", "Keuangan"));

        Assert.Equal(0, result.RecordCount);
        Assert.Contains(
            "There is no departemen 'Keuangan'. The departemen values in the data are: Gudang, Produksi, Quality Control.",
            result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task I3_counting_per_something_that_is_no_field_is_refused_with_the_choices()
    {
        var result = await CountAsync(("per", "sepatu"));

        Assert.False(result.Succeeded);
        Assert.Equal("'per' must be one or two of: dept, kota, pendidikan, umur, masa_kerja, tahun_lahir, tahun_masuk (got 'sepatu').", result.Content);
    }

    [Fact]
    public async Task I4_when_the_HR_system_is_down_yesterdays_copy_is_used_and_its_day_said()
    {
        await ListAsync();
        _clock.Now = Sunday.AddDays(1);
        _hr.Failure = new RemoteToolServerException(RemoteToolServerError.Unreachable, "The HR API is not reachable.");

        var result = await ListAsync(("dept", "Gudang"));

        Assert.True(result.Succeeded);
        Assert.StartsWith("Data as of 2026-12-20: the HR system could not be reached today, so this is the last data it gave.", result.Content, StringComparison.Ordinal);
        Assert.Contains("from which day it is", Toolbox.AnswerInstructions(new DateOnly(2026, 12, 21), [result]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task I5_without_any_copy_the_HR_system_being_down_is_said_without_guessing()
    {
        _hr.Failure = new RemoteToolServerException(RemoteToolServerError.Unreachable, "The HR API is not reachable.");

        var result = await CountAsync(("per", "dept"));

        Assert.False(result.Succeeded);
        Assert.Equal("The HR system could not be asked. Tell the user that the employee data is not available right now; do not guess.", result.Content);
    }

    [Fact]
    public async Task I6_the_HR_system_is_asked_once_a_day()
    {
        await ListAsync();
        await CountAsync(("per", "dept"));
        _clock.Now = Sunday.AddDays(1);
        await ListAsync();

        Assert.Equal(2, _hr.Fetches);
    }

    [Fact]
    public async Task I8_past_the_employee_limit_lists_are_cut_and_counts_leave_out_names()
    {
        _hr.Employees.Clear();
        _hr.Employees.AddRange(Enumerable.Range(1, 25).Select(number => Staff.Budi with { EmployeeNumber = $"K-{number:D3}" }));

        var list = await ListAsync();
        var count = await CountAsync(("per", "dept"));

        Assert.Contains("Only the first 20 of 25 employees are listed; ask the user to narrow the question.", list.Content, StringComparison.Ordinal);
        Assert.Contains("- Produksi: 25 karyawan (100%)\n", count.Content.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("Names are left out: there are more than 20 employees.", count.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_argument_is_ignored_and_the_model_is_told()
    {
        var result = await ListAsync(("warna", "biru"));

        Assert.Equal(6, result.RecordCount);
        Assert.StartsWith("'warna' is not a filter and was ignored.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancellation_is_not_turned_into_a_tool_error()
    {
        _hr.Failure = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(() => ListAsync());
    }

    // --- Help and other tools ---

    [Fact]
    public async Task The_help_tool_lists_what_can_be_asked_without_asking_the_HR_system()
    {
        var result = await RunAsync(EmployeesFile.HelpTool, ("dept", "Gudang"));

        Assert.True(result.Succeeded);
        Assert.Contains("How many employees per department", result.Content, StringComparison.Ordinal);
        Assert.Equal(0, _hr.Fetches);
    }

    [Fact]
    public async Task The_help_tool_says_attendance_is_asked_in_a_separate_message()
    {
        // The answer source dropdown is gone: the picker chooses Absensi for a message about attendance.
        var result = await RunAsync(EmployeesFile.HelpTool);

        Assert.Contains("Attendance (clock-in and clock-out times, Hadir, Sakit, Cuti) is asked in a separate message", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("answer source", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("data_absensi")]
    [InlineData("ulang_tahun_karyawan")]
    public async Task Another_tool_is_unknown_here_and_the_employee_tools_are_named(string tool)
    {
        var result = await RunAsync(tool);

        Assert.False(result.Succeeded);
        Assert.Contains("Use data_karyawan, jumlah_karyawan or bantuan_karyawan.", result.Content, StringComparison.Ordinal);
        Assert.Equal(0, _hr.Fetches);
    }

    // --- The answer round ---

    [Fact]
    public async Task The_answer_round_gets_the_data_and_is_told_to_give_every_listed_employee_with_every_detail()
    {
        var result = await ListAsync(("dept", "Gudang"));

        var instructions = Toolbox.AnswerInstructions(new DateOnly(2026, 12, 20), [result]);

        Assert.Contains(("<employee_data>\n" + result.Content).ReplaceLineEndings("\n"), instructions.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("name every employee listed in the data", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("For a count of employees per group", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("chart", instructions, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task For_a_count_the_answer_round_is_told_to_give_every_group_and_no_other_numbers()
    {
        var result = await CountAsync(("per", "masa kerja"));

        var instructions = Toolbox.AnswerInstructions(new DateOnly(2026, 12, 20), [result]);

        Assert.Contains("give every group listed in the data with its count and percentage, including the last one", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("name every employee listed in the data", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_a_chart_was_drawn_the_answer_round_is_told_it_is_already_shown()
    {
        var result = await CountAsync(("per", "kota"), ("jenis", "pie"));

        var instructions = Toolbox.AnswerInstructions(new DateOnly(2026, 12, 20), [result]);

        Assert.Contains("already drawn", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void Attendance_asked_with_employees_is_to_be_asked_in_a_separate_message()
    {
        // Measured end to end after the dropdown was removed: "data karyawan K-002 dan absensinya" was answered with
        // "Untuk absensi, absensi diminta dengan sumber Absensi", a choice the user no longer has.
        var instructions = Toolbox.AnswerInstructions(new DateOnly(2026, 12, 20), []);

        Assert.Contains("say that attendance can be asked in a separate message", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("answer source", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_answer_round_is_told_to_write_a_table_when_one_is_asked()
    {
        Assert.Contains("write a markdown table", Toolbox.AnswerInstructions(new DateOnly(2026, 12, 20), []), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nobody_is_sent_to_attendance_while_it_is_turned_off()
    {
        var without = EmployeesFile.Toolbox(_hr, _clock, attendanceIsOffered: false);
        var help = new ChatToolCall(EmployeesFile.HelpTool, new Dictionary<string, string>());

        var told = (await without.RunAsync(help, Question, Ct)).Content;
        Assert.DoesNotContain("attendance", told, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("this data is not available", without.AnswerInstructions(new DateOnly(2026, 12, 20), []), StringComparison.Ordinal);
        Assert.DoesNotContain("separate message", without.AnswerInstructions(new DateOnly(2026, 12, 20), []), StringComparison.Ordinal);

        Assert.EndsWith("Cuti) is asked in a separate message.", (await Toolbox.RunAsync(help, Question, Ct)).Content, StringComparison.Ordinal);
        Assert.Contains("attendance can be asked in a separate message", Toolbox.AnswerInstructions(new DateOnly(2026, 12, 20), []), StringComparison.Ordinal);
    }

    // --- Follow-up questions ---

    [Fact]
    public void A_follow_up_is_rewritten_with_the_rules_for_any_data_and_examples_about_employees()
    {
        var guide = Toolbox.FollowUp;

        Assert.Equal(("the company's employees", "employees"), (guide.About, guide.Topic));
        Assert.Empty(guide.Rules);
        Assert.NotEmpty(guide.Examples);
        Assert.All(guide.Examples, example => Assert.Contains("\" -> \"", example, StringComparison.Ordinal));
    }

    [Fact]
    public void The_examples_of_a_rewrite_name_nobody_and_nothing_of_the_data()
    {
        // A small model copies examples; a copied value then shows instead of passing for an answer.
        var values = Staff.All
            .SelectMany(employee => new[] { employee.EmployeeNumber, employee.Name.Split(' ')[0], employee.Department, employee.City!, employee.EducationLevel! })
            .Distinct();

        Assert.All(values, value => Assert.DoesNotContain(Toolbox.FollowUp.Examples, example => example.Contains(value, StringComparison.OrdinalIgnoreCase)));
    }

    [Theory]
    [InlineData("jumlah pegawai Gudang per lama kerja", "kalau Produksi?", "jumlah pegawai Gudang per lama kerja", "it lost \"Produksi\" of the last message")]
    [InlineData("siapa saja karyawan Gudang?", "yang lulusan D3 saja", "siapa saja karyawan Gudang yang lulusan S1?", "it lost \"D3\" of the last message")]
    [InlineData("karyawan yang umurnya di atas 30", "bikin chart berdasarkan umur", "karyawan yang umurnya di atas 30 berdasarkan umur", "it lost \"chart\" of the last message")]
    public void A_rewrite_must_keep_the_names_numbers_and_chart_of_the_message(string earlier, string message, string rewritten, string problem) =>
        Assert.Equal([problem], Toolbox.RewriteProblems(new FollowUpRewrite(message, rewritten, [earlier], new DateOnly(2026, 12, 20))).Select(problem => problem.Clause));

    [Theory]
    [InlineData("jumlah pegawai Gudang per lama kerja", "kalau Produksi?", "jumlah pegawai Produksi per lama kerja")]
    [InlineData("siapa saja karyawan Gudang?", "yang lulusan D3 saja", "siapa saja karyawan Gudang yang lulusan D3?")]
    [InlineData("siapa yang ulang tahun bulan ini?", "kalau bulan depan?", "siapa yang ulang tahun bulan depan?")]
    [InlineData("siapa saja karyawan Gudang?", "siapa yang ulang tahun kerja Januari?", "siapa yang ulang tahun kerja Januari?")]
    public void A_rewrite_that_keeps_them_has_no_problems(string earlier, string message, string rewritten) =>
        Assert.Empty(Toolbox.RewriteProblems(new FollowUpRewrite(message, rewritten, [earlier], new DateOnly(2026, 12, 20))));

    /// <summary>
    /// Found by the project owner: after "karyawan yang tinggal di Bekasi siapa saja?" the pie chart of everyone per city showed
    /// Bekasi only (llama3.1:8b, 3 of 3). A question that says what it wants, and of whom, is a new one.
    /// </summary>
    [Theory]
    [InlineData("pie chart karyawan per kota", "karyawan yang tinggal di Bekasi siapa saja? pie chart per kota")]
    [InlineData("pie chart karyawan per kota", "pie chart karyawan Bekasi per kota")]
    [InlineData("berapa karyawan per departemen?", "berapa karyawan per departemen yang tinggal di Bekasi?")]
    [InlineData("siapa saja pegawai lulusan D3?", "siapa saja pegawai lulusan D3 yang tinggal di Bekasi?")]
    public void A_new_question_gets_nothing_of_the_earlier_one(string message, string rewritten)
    {
        var problem = Assert.Single(Problems("karyawan yang tinggal di Bekasi siapa saja?", message, rewritten));

        Assert.Contains("ekasi", problem, StringComparison.Ordinal);
        Assert.EndsWith("of an earlier message, but the last message is a new question: return it unchanged", problem, StringComparison.Ordinal);
        Assert.Empty(Problems("karyawan yang tinggal di Bekasi siapa saja?", message, message));
    }

    [Theory]
    [InlineData("kalau Gudang saja?", "karyawan Gudang yang tinggal di Bekasi siapa saja?")]
    [InlineData("kalau karyawan Gudang siapa saja?", "karyawan Gudang yang tinggal di Bekasi siapa saja?")]
    [InlineData("pie chart per departemen", "pie chart per departemen karyawan yang tinggal di Bekasi")]
    [InlineData("bikin pie chart karyawan", "bikin pie chart karyawan yang tinggal di Bekasi")]
    [InlineData("berapa rata-rata umur karyawan tersebut?", "berapa rata-rata umur karyawan yang tinggal di Bekasi tersebut?")]
    [InlineData("karyawan Gudang", "karyawan Gudang yang tinggal di Bekasi")]
    public void A_question_that_goes_on_with_the_earlier_one_may_get_its_conditions(string message, string rewritten) =>
        Assert.Empty(Problems("karyawan yang tinggal di Bekasi siapa saja?", message, rewritten));

    private IEnumerable<string> Problems(string earlier, string message, string rewritten) =>
        Toolbox.RewriteProblems(new FollowUpRewrite(message, rewritten, [earlier], new DateOnly(2026, 12, 20))).Select(problem => problem.Clause);

    // --- "bukan" that nobody asked for ---

    /// <summary>"kalau Gudang saja?" asked as everyone but Gudang (llama3.1:8b): the chart showed the four others.</summary>
    [Fact]
    public async Task A_department_the_question_only_names_is_not_left_out()
    {
        var result = await AskedAsync("pie chart karyawan per kota, Gudang saja", EmployeesFile.CountTool, ("dept", "bukan Gudang"), ("per", "kota"), ("jenis", "pie"));

        Assert.Equal(2, result.RecordCount);
        Assert.Equal(["Bekasi", "Cikarang"], result.Chart!.Categories);
        Assert.Equal("Gudang", result.Arguments!["dept"]);
    }

    /// <summary>The model filled in the example of its instructions (dept="bukan Produksi") next to the city.</summary>
    [Fact]
    public async Task A_department_left_out_that_is_not_in_the_question_is_no_filter()
    {
        var result = await AskedAsync("karyawan yang tinggal di Bekasi", EmployeesFile.ListTool, ("kota", "Bekasi"), ("dept", "bukan Produksi"));

        Assert.Equal(["Budi Santoso", "Andi Wijaya", "Rina Marlina"], Listed(result));
        Assert.Equal(["dept"], result.LeftOut);
    }

    [Theory]
    [InlineData("siapa saja karyawan selain Produksi?")]
    [InlineData("karyawan slain Produksi")]
    [InlineData("karyawan di luar Produksi")]
    [InlineData("kalau yang bukan Produksi?")]
    public async Task A_department_the_question_leaves_out_is_left_out(string question)
    {
        var result = await AskedAsync(question, EmployeesFile.ListTool, ("dept", "bukan Produksi"));

        Assert.Equal(["Andi Wijaya", "Dewi Kartika", "Agus Setiawan", "Rina Marlina"], Listed(result));
        Assert.Null(result.Arguments);
        Assert.Empty(result.LeftOut);
    }

    private Task<ChatToolResult> AskedAsync(string question, string tool, params (string Name, string Value)[] arguments) => Toolbox.RunAsync(
        new ChatToolCall(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value)),
        new AskedQuestion(question, new DateOnly(2026, 12, 20)),
        Ct);

    private Task<ChatToolResult> ListAsync(params (string Name, string Value)[] arguments) => RunAsync(EmployeesFile.ListTool, arguments);

    private Task<ChatToolResult> CountAsync(params (string Name, string Value)[] arguments) => RunAsync(EmployeesFile.CountTool, arguments);

    // Of the question the tools only read whether it leaves something out; this one does, so every argument is taken as given.
    private static readonly AskedQuestion Question = new("bukan yang lain", new DateOnly(2026, 12, 20));

    private Task<ChatToolResult> RunAsync(string tool, params (string Name, string Value)[] arguments) => Toolbox.RunAsync(
        new ChatToolCall(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value)),
        Question with { Today = DateOnly.FromDateTime(_clock.Now.UtcDateTime) },
        Ct);

    /// <summary>The names of the employees listed, in order: "- Budi Santoso (NIK K-001), ..." lines.</summary>
    private static List<string> Listed(ChatToolResult result) =>
        [.. EmployeeLine().Matches(result.Content).Select(match => match.Groups["name"].Value)];

    /// <summary>The group lines of a count, without the leading "- ".</summary>
    private static List<string> GroupLines(ChatToolResult result) =>
        [.. result.Content.ReplaceLineEndings("\n").Split('\n').Where(line => line.StartsWith("- ", StringComparison.Ordinal)).Select(line => line[2..])];

    private static List<string> GroupLabels(ChatToolResult result) => [.. GroupLines(result).Select(line => line[..line.IndexOf(':', StringComparison.Ordinal)])];

    [GeneratedRegex(@"^- (?<name>[^(\n]+) \(NIK ", RegexOptions.Multiline)]
    private static partial Regex EmployeeLine();
}
