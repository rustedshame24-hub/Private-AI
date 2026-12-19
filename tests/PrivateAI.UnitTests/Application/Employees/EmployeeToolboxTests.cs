using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Employees;
using PrivateAI.Domain.Conversations;
using PrivateAI.UnitTests.Application.Attendance;
using static PrivateAI.UnitTests.Application.Attendance.People;
using Staff = PrivateAI.UnitTests.Application.Attendance.Employees;

namespace PrivateAI.UnitTests.Application.Employees;

/// <summary>
/// The employee tools the model may call when the user picks the answer source "Karyawan". Kept apart from the
/// attendance tools, so each menu stays short. The toolbox cleans the model's arguments, asks the HR system and does
/// every count, so a small model only has to copy names and numbers.
/// </summary>
public sealed class EmployeeToolboxTests
{
    private readonly FakeAttendanceSource _hr = new();
    private readonly AttendanceOptions _options = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- What the model is offered ---

    [Fact]
    public void Three_employee_tools_and_a_help_tool_are_offered_with_every_argument_optional()
    {
        var tools = CreateToolbox().Tools;

        Assert.Equal(
            [EmployeeToolbox.EmployeesToolName, EmployeeToolbox.ServiceYearsToolName, EmployeeToolbox.BirthdaysToolName, EmployeeToolbox.HelpToolName],
            tools.Select(tool => tool.Name));
        Assert.Equal(["karyawan", "dept", "kota", "pendidikan", "umur", "masa_kerja"], tools[0].Parameters.Select(parameter => parameter.Name));
        Assert.Equal(["dept", "jenis"], tools[1].Parameters.Select(parameter => parameter.Name));
        Assert.Equal(["dept", "dari", "sampai"], tools[2].Parameters.Select(parameter => parameter.Name));
        Assert.Empty(tools[3].Parameters);
        Assert.All(tools.SelectMany(tool => tool.Parameters), parameter => Assert.False(parameter.Required));
    }

    [Fact]
    public void Parameter_descriptions_give_no_sample_values_the_model_could_copy()
    {
        var parameters = CreateToolbox().Tools.SelectMany(tool => tool.Parameters);

        Assert.All(parameters, parameter => Assert.DoesNotMatch(@"\d|e\.g\.", parameter.Description));
    }

    [Fact]
    public void Room_is_kept_for_every_employee_the_model_may_be_shown()
    {
        var fewer = CreateToolbox().ReservedTokens;
        _options.MaxEmployeesForModel *= 2;

        Assert.True(CreateToolbox().ReservedTokens > fewer);
    }

    // --- data_karyawan ---

    [Fact]
    public async Task Every_employee_is_listed_with_their_details_without_asking_for_attendance()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName);

        Assert.True(result.Succeeded);
        Assert.Equal(3, result.RecordCount);
        Assert.Null(result.Chart);
        // Measured with qwen3:8b (2 of 2 at every temperature): without "NIK" it read "nik,nama" as the national ID
        // number, which the data has not, and answered "Data yang diminta tidak ditemukan".
        Assert.Contains("The HR system lists 3 employees (NIK is the company's employee number):", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("of them match", result.Content, StringComparison.Ordinal); // nothing was filtered
        // Age and length of service are worked out by the code: on 2026-12-19 Budi turns 38 and has worked 8 whole years.
        Assert.Contains(
            "- Budi Santoso (NIK K-001), Produksi; masa kerja 8 tahun (masuk kerja 2018-03-05); umur 38 tahun (lahir 1988-12-19); " +
            "pendidikan S1; lulusan S1 Teknik Industri, Universitas Diponegoro; kota Bekasi; alamat Jl. Kenanga No. 14, Bekasi",
            result.Content, StringComparison.Ordinal);
        Assert.Equal(new EmployeeLookup(null, null, null), Assert.Single(_hr.EmployeeLookups));
        Assert.Empty(_hr.Lookups);
    }

    [Theory]
    [InlineData("K-002", "K-002", null)]
    [InlineData("siti", null, "siti")]
    public async Task An_employee_number_or_name_narrows_the_list(string employee, string? number, string? name)
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("karyawan", employee));

        Assert.Equal(new EmployeeLookup(number, name, null), Assert.Single(_hr.EmployeeLookups));
        Assert.Contains("Siti Aminah (NIK K-002)", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Budi", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("karyawan", "departemen")]
    [InlineData("semua", "per-departemen")]
    public async Task Placeholder_values_list_every_employee(string employee, string department)
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("karyawan", employee), ("dept", department));

        Assert.Equal(new EmployeeLookup(null, null, null), Assert.Single(_hr.EmployeeLookups));
        Assert.Equal(2, result.RecordCount);
    }

    [Theory]
    [InlineData("nik,nama")]
    [InlineData("saya mau data employeenya")]
    [InlineData("Data Karyawan")]
    public async Task Words_of_the_request_given_as_the_employee_list_every_employee(string employee)
    {
        // Measured with llama3.1:8b for "saya mau data employeenya nik,nama" (2 of 2): no employee is named like that.
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("karyawan", employee));

        Assert.Equal(new EmployeeLookup(null, null, null), Assert.Single(_hr.EmployeeLookups));
        Assert.Equal(2, result.RecordCount);
    }

    [Fact]
    public async Task A_name_that_only_contains_a_request_word_inside_another_word_is_still_a_name()
    {
        // "Nikolas" and "Danamon" hold "nik" and "nama"; only whole words of the request are dropped.
        _hr.Employees.AddRange([Staff.Budi]);

        await RunAsync(EmployeeToolbox.EmployeesToolName, ("karyawan", "Nikolas Danamon"));

        Assert.Equal(new EmployeeLookup(null, "Nikolas Danamon", null), Assert.Single(_hr.EmployeeLookups));
    }

    [Fact]
    public void The_answer_round_is_told_to_give_every_detail_of_the_employees_listed()
    {
        // Measured with llama3.1:8b for "data karyawan K-002 dan absensinya ..." (2 of 2): only her name and department.
        var employees = new ChatToolResult("The HR system lists 1 employee matching employee number K-002:\n- Siti Aminah (K-002), Produksi; lulusan D3", true, 1);

        var instructions = CreateToolbox().AnswerInstructions(December(18), [employees]);

        Assert.Contains(
            "give every detail the data lists for them (NIK, department, masa kerja and masuk kerja, umur and lahir, pendidikan, lulusan, kota, alamat)",
            instructions, StringComparison.Ordinal);
        // Measured with llama3.1:8b: "siapa karyawan yng kerja sudah lebih 2 tahun" named 3 of the 6 listed.
        Assert.Contains("name every employee listed in the data, and do not leave any out or choose again yourself", instructions, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("No attendance records.", 0)]
    [InlineData("The HR system lists no employees.", 0)]
    [InlineData("No employee in the HR system matches employee number K-099.", 0)]
    public void Without_employees_listed_the_answer_round_says_nothing_about_their_details(string content, int records)
    {
        var instructions = CreateToolbox().AnswerInstructions(December(18), [new(content, true, records)]);

        Assert.DoesNotContain("give every detail", instructions, StringComparison.Ordinal);
    }

    // --- masa_kerja_karyawan: employees per whole year of service ---

    [Fact]
    public async Task Employees_are_counted_per_whole_year_of_service_with_every_year_listed()
    {
        // On 2026-12-19: Agus joined 2015-05-18 (11 years), Budi 2018-03-05 (8), Siti 2020-07-13 (6).
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName);

        Assert.True(result.Succeeded);
        Assert.Equal(3, result.RecordCount);
        Assert.Null(result.Chart);
        Assert.Equal(new EmployeeLookup(null, null, null), Assert.Single(_hr.EmployeeLookups));
        Assert.Empty(_hr.Lookups);
        var content = result.Content.ReplaceLineEndings("\n");
        Assert.Contains("Employees per length of service (masa kerja: whole years from the join date to 2026-12-19), 3 in total:", content, StringComparison.Ordinal);
        // Every year up to the longest, so "berapa yang 1 tahun?" is answered from a line too.
        Assert.Contains("- 0 tahun: 0 karyawan\n- 1 tahun: 0 karyawan\n- 2 tahun: 0 karyawan", content, StringComparison.Ordinal);
        Assert.Contains("- 6 tahun: 1 karyawan (Siti Aminah, NIK K-002)", content, StringComparison.Ordinal);
        Assert.Contains("- 8 tahun: 1 karyawan (Budi Santoso, NIK K-001)", content, StringComparison.Ordinal);
        Assert.Contains("- 11 tahun: 1 karyawan (Agus Setiawan, NIK K-005)", content, StringComparison.Ordinal);
        Assert.DoesNotContain("12 tahun", content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2027, 3, 4, 8)]
    [InlineData(2027, 3, 5, 9)]
    public async Task A_year_of_service_is_complete_on_the_anniversary_of_the_join_date(int year, int month, int day, int years)
    {
        _hr.Employees.Add(Staff.Budi); // joined 2018-03-05

        var result = await CreateToolbox(new DateOnly(year, month, day)).RunAsync(
            new ChatToolCall(EmployeeToolbox.ServiceYearsToolName, new Dictionary<string, string>()), Ct);

        Assert.Contains($"- {years} tahun: 1 karyawan (Budi Santoso, NIK K-001)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Employees_without_a_join_date_or_joining_later_are_counted_apart()
    {
        _hr.Employees.AddRange(
        [
            Staff.Budi,
            new Employee("K-009", "Tono", "Gudang", null, null, null),
            new Employee("K-010", "Wati", "Gudang", null, new DateOnly(2027, 1, 4), null),
        ]);

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName);

        Assert.Equal(3, result.RecordCount);
        Assert.Contains("- 8 tahun: 1 karyawan (Budi Santoso, NIK K-001)", result.Content, StringComparison.Ordinal);
        Assert.Contains("Join date not recorded: 1 karyawan (Tono, NIK K-009).", result.Content, StringComparison.Ordinal);
        Assert.Contains("Joining after today: 1 karyawan (Wati, NIK K-010).", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Past_the_employee_limit_only_the_counts_are_given()
    {
        _options.MaxEmployeesForModel = 2;
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName);

        Assert.Contains("- 8 tahun: 1 karyawan\n", result.Content.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("Budi", result.Content, StringComparison.Ordinal);
        Assert.Contains("Names are left out: there are more than 2 employees.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_department_narrows_the_count_as_the_HR_system_writes_it()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("dept", "gudang"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains("(masa kerja: whole years from the join date to 2026-12-19) in department Gudang, 1 in total:", result.Content, StringComparison.Ordinal);
        Assert.Contains("- 11 tahun: 1 karyawan (Agus Setiawan, NIK K-005)", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Budi", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_department_is_named_with_the_departments_there_are_for_the_count_too()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("dept", "Keuangan"));

        Assert.Equal("There is no department named 'Keuangan'. The departments are: Gudang, Produksi.", result.Content);
    }

    [Fact]
    public async Task Without_employees_there_is_nothing_to_count()
    {
        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName);

        Assert.Equal(0, result.RecordCount);
        Assert.Equal("The HR system lists no employees.", result.Content);
    }

    [Fact]
    public async Task An_HR_outage_is_reported_for_the_count_too()
    {
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "The HR API is not reachable.");

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName);

        Assert.False(result.Succeeded);
        Assert.Contains("employee data is not available right now; do not guess", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_bar_chart_of_employees_per_year_of_service_is_drawn_when_asked()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("jenis", "batang"));

        var chart = Assert.IsType<MessageChart>(result.Chart);
        Assert.Equal(ChartKind.Bar, chart.Kind);
        Assert.Equal("Jumlah karyawan per masa kerja", chart.Title);
        Assert.Equal([.. Enumerable.Range(0, 12).Select(years => $"{years} tahun")], chart.Categories);
        var series = Assert.Single(chart.Series);
        Assert.Equal("Karyawan", series.Name);
        Assert.Equal([0, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 1], series.Values);
        Assert.StartsWith("A bar chart \"Jumlah karyawan per masa kerja\" of the counts below was drawn for the user.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pie_chart_shows_only_the_years_someone_has_served()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("jenis", "pie"));

        var chart = Assert.IsType<MessageChart>(result.Chart);
        Assert.Equal(ChartKind.Pie, chart.Kind);
        Assert.Equal(["6 tahun", "8 tahun", "11 tahun"], chart.Categories);
        Assert.Equal([1, 1, 1], Assert.Single(chart.Series).Values);
    }

    [Fact]
    public async Task A_pie_of_more_than_six_years_is_drawn_as_bars()
    {
        // Six slices is what the UI's colours keep apart (AttendanceChart.MaxPieSlices).
        _hr.Employees.AddRange(Enumerable.Range(1, 7).Select(years =>
            new Employee($"K-1{years:00}", $"Karyawan {years}", "Gudang", null, new DateOnly(2026 - years, 1, 1), null)));

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("jenis", "pie"));

        Assert.Equal(ChartKind.Bar, result.Chart?.Kind);
        Assert.Contains("A pie chart would have 7 slices, so a bar chart was drawn.", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("")]
    public async Task Without_a_chart_type_no_chart_is_drawn(string kind)
    {
        _hr.Employees.Add(Staff.Budi);

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("jenis", kind));

        Assert.Null(result.Chart);
        Assert.DoesNotContain("chart", result.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_unknown_chart_type_is_explained_before_the_HR_system_is_asked()
    {
        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("jenis", "garis"));

        Assert.False(result.Succeeded);
        Assert.Equal("'jenis' must be one of pie, bar (got 'garis').", result.Content);
        Assert.Empty(_hr.EmployeeLookups);
    }

    [Fact]
    public async Task Without_join_dates_there_is_no_chart_to_draw()
    {
        _hr.Employees.Add(new Employee("K-009", "Tono", "Gudang", null, null, null));

        var result = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("jenis", "bar"));

        Assert.Null(result.Chart);
        Assert.Contains("Join date not recorded: 1 karyawan (Tono, NIK K-009).", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void The_model_is_shown_when_to_count_employees_per_length_of_service()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains($"call {EmployeeToolbox.ServiceYearsToolName}; it needs no dates", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"berapa karyawan yang sudah bekerja 3 tahun?\" -> {EmployeeToolbox.ServiceYearsToolName}()", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"jumlah pegawai Gudang per lama kerja\" -> {EmployeeToolbox.ServiceYearsToolName}(dept=\"Gudang\")", instructions, StringComparison.Ordinal);
    }


    [Fact]
    public async Task Details_the_HR_system_does_not_have_are_said_to_be_not_recorded()
    {
        _hr.Employees.Add(new Employee("K-009", "Tono", "Gudang", null, null, null));

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName);

        Assert.Contains(
            "- Tono (NIK K-009), Gudang; masuk kerja tidak tercatat; lahir tidak tercatat; pendidikan tidak tercatat; lulusan tidak tercatat; kota tidak tercatat; alamat tidak tercatat",
            result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_department_in_other_letter_case_is_still_found()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("dept", "gudang"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains("Agus Setiawan (NIK K-005)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_department_that_does_not_exist_names_the_departments_there_are()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("dept", "Keuangan"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Contains("There is no department named 'Keuangan'. The departments are: Gudang, Produksi.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_employee_found_is_said_plainly()
    {
        _hr.Employees.Add(Staff.Budi);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("karyawan", "K-099"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Contains("No employee in the HR system matches employee number K-099.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_long_list_is_cut_and_the_model_is_told_to_narrow_it()
    {
        _options.MaxEmployeesForModel = 2;
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName);

        Assert.Equal(3, result.RecordCount);
        Assert.DoesNotContain("Agus", result.Content, StringComparison.Ordinal);
        Assert.Contains("Only the first 2 of 3 employees are listed; ask the user to name a department or an employee.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_HR_system_being_down_is_said_without_guessing()
    {
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "The HR API is not reachable.");

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName);

        Assert.False(result.Succeeded);
        Assert.Contains("not available right now; do not guess", result.Content, StringComparison.Ordinal);
    }

    // --- data_karyawan filters: city, education level, age, length of service ---

    [Fact]
    public async Task City_and_education_level_are_asked_from_the_HR_system_without_a_leading_kota()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("kota", "Kota Bekasi"), ("pendidikan", "S1"));

        Assert.Equal(new EmployeeLookup(null, null, null, "Bekasi", "S1"), Assert.Single(_hr.EmployeeLookups));
        Assert.Equal(1, result.RecordCount);
        Assert.Contains("matching city (kota) Bekasi and education level (pendidikan) S1", result.Content, StringComparison.Ordinal);
        Assert.Contains("Budi Santoso (NIK K-001)", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("kota", "pendidikan")]
    [InlineData("semua kota", "semua pendidikan")]
    public async Task Placeholder_city_and_education_level_list_every_employee(string city, string level)
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("kota", city), ("pendidikan", level));

        Assert.Equal(new EmployeeLookup(null, null, null), Assert.Single(_hr.EmployeeLookups));
        Assert.Equal(2, result.RecordCount);
    }

    [Theory]
    [InlineData("kota", "cikarang", 2)]
    [InlineData("pendidikan", "s-1", 1)]
    [InlineData("pendidikan", "smk", 1)]
    public async Task A_city_or_education_level_written_another_way_is_still_found(string argument, string value, int found)
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, (argument, value));

        Assert.Equal(found, result.RecordCount);
        Assert.Equal(2, _hr.EmployeeLookups.Count); // as asked, then everyone to match the value
    }

    [Fact]
    public async Task A_city_that_does_not_exist_names_the_cities_there_are()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("kota", "Bandung"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Equal("There is no city (kota) named 'Bandung'. The cities are: Bekasi, Cikarang.", result.Content);
    }

    [Fact]
    public async Task An_age_comparison_is_worked_out_by_the_code_in_whole_years()
    {
        // On 2026-12-19: Agus is 54, Budi 38, Siti 31.
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("umur", ">50"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains("The HR system lists 1 employee matching age (umur) 51 years or more", result.Content, StringComparison.Ordinal);
        Assert.Contains("Agus Setiawan (NIK K-005)", result.Content, StringComparison.Ordinal);
        Assert.Contains("umur 54 tahun (lahir 1972-09-30)", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Budi", result.Content, StringComparison.Ordinal);
        Assert.Equal(new EmployeeLookup(null, null, null), Assert.Single(_hr.EmployeeLookups)); // the HR system knows no ages
    }

    [Fact]
    public async Task A_length_of_service_comparison_is_worked_out_by_the_code_in_whole_years()
    {
        // On 2026-12-19: Agus has worked 11 whole years, Budi 8, Siti 6.
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("masa_kerja", "lebih dari 7 tahun"));

        Assert.Equal(2, result.RecordCount);
        Assert.Contains("matching length of service (masa kerja) 8 years or more", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Siti", result.Content, StringComparison.Ordinal);
        // Measured with llama3.1:8b: without this line it named only the longest serving of those listed (3 of 3).
        Assert.Contains("All 2 of them match: Budi Santoso, Agus Setiawan.", result.Content, StringComparison.Ordinal);

    }

    [Theory]
    [InlineData(">50", "51 years or more")]
    [InlineData("di atas 50", "51 years or more")]
    [InlineData("diatas 50 tahun", "51 years or more")]
    [InlineData("more than 50", "51 years or more")]
    [InlineData(">=40", "40 years or more")]
    [InlineData("40 tahun ke atas", "40 years or more")]
    [InlineData("minimal 40", "40 years or more")]
    [InlineData("lebih dari atau sama dengan 40", "40 years or more")]
    [InlineData("<30", "29 years or less")]
    [InlineData("di bawah 30", "29 years or less")]
    [InlineData("<=30", "30 years or less")]
    [InlineData("maksimal 30 tahun", "30 years or less")]
    [InlineData("tidak lebih dari 30", "30 years or less")]
    [InlineData("30-40", "30 to 40 years")]
    [InlineData("antara 40 dan 30", "30 to 40 years")]
    [InlineData("35", "exactly 35 years")]
    public async Task Comparisons_are_read_as_the_user_wrote_them(string comparison, string range)
    {
        _hr.Employees.Add(Staff.Budi);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("umur", comparison));

        Assert.Contains($"age (umur) {range}", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Less_than_a_number_of_years_of_service_is_also_read_from_belum()
    {
        _hr.Employees.Add(Staff.Budi);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("masa_kerja", "belum 2 tahun"));

        Assert.Equal("No employee in the HR system matches length of service (masa kerja) 1 year or less.", result.Content);
    }

    [Theory]
    [InlineData("tua")]
    [InlineData("2,5")]
    [InlineData("20 30 40")]
    public async Task An_unreadable_comparison_is_explained_before_the_HR_system_is_asked(string comparison)
    {
        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("umur", comparison));

        Assert.False(result.Succeeded);
        Assert.Equal($"'umur' must be whole years with a comparison, like >50, <30, >=40 or 30-40 (got '{comparison}').", result.Content);
        Assert.Empty(_hr.EmployeeLookups);
    }

    [Fact]
    public async Task Employees_without_the_date_are_left_out_of_a_comparison_and_counted()
    {
        _hr.Employees.AddRange([Staff.Agus, new Employee("K-009", "Tono", "Gudang", null, null, null)]);

        var result = await RunAsync(EmployeeToolbox.EmployeesToolName, ("umur", ">50"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains("1 more employee is left out: the HR system has no birth date or join date for them.", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(18, 37)]
    [InlineData(19, 38)]
    public async Task An_age_goes_up_on_the_birthday(int day, int age)
    {
        _hr.Employees.Add(Staff.Budi); // born 1988-12-19

        var result = await CreateToolbox(December(day)).RunAsync(
            new ChatToolCall(EmployeeToolbox.EmployeesToolName, new Dictionary<string, string>()), Ct);

        Assert.Contains($"umur {age} tahun (lahir 1988-12-19)", result.Content, StringComparison.Ordinal);
    }

    // --- ulang_tahun_karyawan ---

    [Fact]
    public async Task Without_dates_the_birthdays_of_today_are_listed_with_the_age_turned()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Siti, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.BirthdaysToolName);

        Assert.True(result.Succeeded);
        Assert.Equal(1, result.RecordCount);
        Assert.Equal(
            "Birthdays (ulang tahun) today (2026-12-19): 1 karyawan:\n- 2026-12-19: Budi Santoso (NIK K-001), Produksi; ulang tahun ke-38 (lahir 1988-12-19)",
            result.Content.ReplaceLineEndings("\n"));
        Assert.Equal(new EmployeeLookup(null, null, null), Assert.Single(_hr.EmployeeLookups));
        Assert.Empty(_hr.Lookups);
    }

    [Fact]
    public async Task Birthdays_in_a_period_are_listed_in_date_order_also_across_the_new_year()
    {
        _hr.Employees.AddRange(
        [
            Staff.Budi,
            new Employee("K-010", "Wati", "Gudang", null, null, null, new DateOnly(2000, 1, 5)),
            new Employee("K-011", "Yanto", "Gudang", null, null, null, new DateOnly(1990, 12, 30)),
        ]);

        var result = await RunAsync(EmployeeToolbox.BirthdaysToolName, ("dari", "2026-12-15"), ("sampai", "2027-01-14"));

        Assert.Equal(3, result.RecordCount);
        var content = result.Content.ReplaceLineEndings("\n");
        Assert.Contains("Birthdays (ulang tahun) from 2026-12-15 to 2027-01-14: 3 karyawan:", content, StringComparison.Ordinal);
        Assert.Contains(
            "- 2026-12-19: Budi Santoso (NIK K-001), Produksi; ulang tahun ke-38 (lahir 1988-12-19)\n" +
            "- 2026-12-30: Yanto (NIK K-011), Gudang; ulang tahun ke-36 (lahir 1990-12-30)\n" +
            "- 2027-01-05: Wati (NIK K-010), Gudang; ulang tahun ke-27 (lahir 2000-01-05)",
            content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2027-02-28", 27)]
    [InlineData("2028-02-29", 28)]
    public async Task A_birthday_on_29_February_falls_on_28_February_in_other_years(string day, int age)
    {
        _hr.Employees.Add(new Employee("K-012", "Lia", "Gudang", null, null, null, new DateOnly(2000, 2, 29)));

        var result = await RunAsync(EmployeeToolbox.BirthdaysToolName, ("dari", day), ("sampai", day));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains($"ulang tahun ke-{age} (lahir 2000-02-29)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_birthday_is_said_plainly_with_whoever_has_no_birth_date()
    {
        _hr.Employees.AddRange([Staff.Budi, new Employee("K-009", "Tono", "Gudang", null, null, null)]);

        var result = await RunAsync(EmployeeToolbox.BirthdaysToolName, ("dari", "2026-12-25"), ("sampai", "2026-12-25"));

        Assert.Equal(0, result.RecordCount);
        Assert.Equal("No employee has a birthday on 2026-12-25.\nBirth date not recorded for 1 karyawan.", result.Content.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task Birthdays_of_one_department_are_asked_from_the_HR_system()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Agus]);

        var result = await RunAsync(EmployeeToolbox.BirthdaysToolName, ("dept", "Gudang"));

        Assert.Equal(new EmployeeLookup(null, null, "Gudang"), Assert.Single(_hr.EmployeeLookups));
        Assert.Equal("No employee in department Gudang has a birthday today (2026-12-19).", result.Content);
    }

    [Fact]
    public async Task A_period_longer_than_a_year_is_refused_before_the_HR_system_is_asked()
    {
        var result = await RunAsync(EmployeeToolbox.BirthdaysToolName, ("dari", "2026-01-01"), ("sampai", "2027-01-31"));

        Assert.False(result.Succeeded);
        Assert.Contains("ask for at most 366 days", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.EmployeeLookups);
    }

    [Fact]
    public void The_model_is_shown_birthday_periods_worked_out_from_today()
    {
        var instructions = CreateToolbox().Instructions(December(18)); // a Friday

        Assert.Contains($"\"ada yang berulang tahun hari ini?\" -> {EmployeeToolbox.BirthdaysToolName}(dari=\"2026-12-18\", sampai=\"2026-12-18\")", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"ulang tahun karyawan minggu ini\" -> {EmployeeToolbox.BirthdaysToolName}(dari=\"2026-12-14\", sampai=\"2026-12-20\")", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"siapa yang ulang tahun bulan depan?\" -> {EmployeeToolbox.BirthdaysToolName}(dari=\"2027-01-01\", sampai=\"2027-01-31\")", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_model_is_shown_how_to_ask_by_city_education_age_and_length_of_service()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains($"\"pegawai yang tinggal di Karawang\" -> {EmployeeToolbox.EmployeesToolName}(kota=\"Karawang\")", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"karyawan lulusan SMK siapa saja?\" -> {EmployeeToolbox.EmployeesToolName}(pendidikan=\"SMK\")", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"karyawan yang usianya 40 tahun ke atas\" -> {EmployeeToolbox.EmployeesToolName}(umur=\">=40\")", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"siapa yang masa kerjanya kurang dari 5 tahun?\" -> {EmployeeToolbox.EmployeesToolName}(masa_kerja=\"<5\")", instructions, StringComparison.Ordinal);
        Assert.Contains("the code works out the years", instructions, StringComparison.Ordinal);
    }

    // --- Instructions for the two rounds ---

    [Fact]
    public void The_model_is_shown_how_to_ask_for_employees_without_any_attendance_tool()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains("Today is 2026-12-18 (Friday)", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"tampilkan semua nik dan nama karyawan\" -> {EmployeeToolbox.EmployeesToolName}()", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"data karyawan K-001\" -> {EmployeeToolbox.EmployeesToolName}(karyawan=\"K-001\")", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain(AttendanceToolbox.SearchToolName, instructions, StringComparison.Ordinal);
        Assert.DoesNotContain(AttendanceToolbox.ChartToolName, instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chart_of_employees_per_length_of_service_is_asked_only_when_the_user_wants_one()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains("Give jenis only when the user asks for a chart, graph or diagram.", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"grafik batang karyawan per masa kerja\" -> {EmployeeToolbox.ServiceYearsToolName}(jenis=\"bar\")", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void Questions_about_what_can_be_asked_go_to_the_help_tool_and_greetings_to_no_tool()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains($"If the user asks what you can do, call {EmployeeToolbox.HelpToolName}", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"data karyawan apa saja yang bisa ditanyakan?\" -> {EmployeeToolbox.HelpToolName}()", instructions, StringComparison.Ordinal);
        Assert.Contains("(a greeting or thanks, for example), reply briefly without calling a tool", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_help_tool_lists_what_can_be_asked_without_asking_the_HR_system()
    {
        var result = await RunAsync(EmployeeToolbox.HelpToolName, ("karyawan", "semua"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Empty(_hr.EmployeeLookups);
        Assert.Contains(
            "employee number (NIK), name, department, education level (pendidikan), where they studied (lulusan), city (kota), birth date and age, join date and length of service, and address",
            result.Content, StringComparison.Ordinal);
        Assert.Contains("age (umur, for example older than 50) or length of service (masa kerja, for example more than 2 years)", result.Content, StringComparison.Ordinal);
        Assert.Contains("Birthdays (ulang tahun): who has a birthday today", result.Content, StringComparison.Ordinal);
        Assert.Contains("per length of service (masa kerja)", result.Content, StringComparison.Ordinal);
        // Attendance has its own answer source, so the help says where to ask for it.
        Assert.Contains("is asked with the answer source Absensi", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_attendance_tool_is_unknown_here_and_the_employee_tools_are_named()
    {
        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        Assert.False(result.Succeeded);
        Assert.Contains(
            $"Use {EmployeeToolbox.EmployeesToolName}, {EmployeeToolbox.ServiceYearsToolName}, {EmployeeToolbox.BirthdaysToolName} or {EmployeeToolbox.HelpToolName}.",
            result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.EmployeeLookups);
        Assert.Empty(_hr.Lookups);
    }

    [Fact]
    public async Task Cancellation_is_not_turned_into_a_tool_error()
    {
        _hr.Failure = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(() => RunAsync(EmployeeToolbox.EmployeesToolName));
    }

    [Fact]
    public void The_answer_round_gets_the_results_as_employee_data_to_answer_from()
    {
        ChatToolResult[] results =
        [
            new("The HR system lists 1 employee (NIK is the company's employee number):\n- Siti Aminah (NIK K-002), Produksi", true, 1),
            new("The HR API is not reachable. Tell the user that the employee data is not available right now; do not guess.", false, 0),
        ];

        var instructions = CreateToolbox().AnswerInstructions(December(18), results).ReplaceLineEndings("\n");

        Assert.Contains("Copy names, employee numbers (NIK), dates, ages, years and addresses exactly", instructions, StringComparison.Ordinal);
        Assert.Contains("do not work out ages or years yourself", instructions, StringComparison.Ordinal);
        var data = instructions[instructions.IndexOf("<employee_data>\n", StringComparison.Ordinal)..];
        Assert.EndsWith("</employee_data>", data, StringComparison.Ordinal);
        Assert.Contains(results[0].Content, data, StringComparison.Ordinal);
        Assert.Contains(results[1].Content, data, StringComparison.Ordinal);
        Assert.DoesNotContain("attendance_data", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task For_a_count_per_year_of_service_the_answer_round_is_told_to_give_every_year_asked_about()
    {
        // Measured with llama3.1:8b: "... misalnya 1 tahun, 2 tahun berapa byk" was answered without the years that
        // have no one, and without the longest one (1 of 1).
        _hr.Employees.AddRange([Staff.Budi, Staff.Agus]);
        var count = await RunAsync(EmployeeToolbox.ServiceYearsToolName);

        var instructions = CreateToolbox().AnswerInstructions(December(18), [count]);

        Assert.Contains("give the count of every year the user asked about, also when it is 0 karyawan", instructions, StringComparison.Ordinal);
        Assert.Contains("give every year that has employees, up to the longest", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_count_per_year_of_service_the_answer_round_says_nothing_about_years()
    {
        _hr.Employees.Add(Staff.Budi);
        var list = await RunAsync(EmployeeToolbox.EmployeesToolName);

        var instructions = CreateToolbox().AnswerInstructions(December(18), [list]);

        Assert.DoesNotContain("every year", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_a_chart_was_drawn_the_answer_round_is_told_it_is_already_shown()
    {
        _hr.Employees.AddRange([Staff.Budi, Staff.Agus]);
        var chart = await RunAsync(EmployeeToolbox.ServiceYearsToolName, ("jenis", "bar"));

        var instructions = CreateToolbox().AnswerInstructions(December(18), [chart]);

        Assert.Contains("already drawn", instructions, StringComparison.Ordinal);
        Assert.Contains("never say that you cannot show", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_chart_the_answer_round_says_nothing_about_charts()
    {
        _hr.Employees.Add(Staff.Budi);
        var count = await RunAsync(EmployeeToolbox.ServiceYearsToolName);

        var instructions = CreateToolbox().AnswerInstructions(December(18), [count]);

        Assert.DoesNotContain("chart", instructions, StringComparison.OrdinalIgnoreCase);
    }

    // Midday UTC, so the local date is 2026-12-19 in every time zone from UTC-11 to UTC+11.
    private EmployeeToolbox CreateToolbox() => CreateToolbox(new DateOnly(2026, 12, 19));

    private EmployeeToolbox CreateToolbox(DateOnly today) =>
        new(_hr, _options, new FixedTimeProvider(new DateTimeOffset(today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero)));

    private Task<ChatToolResult> RunAsync(string tool, params (string Name, string Value)[] arguments) =>
        CreateToolbox().RunAsync(
            new ChatToolCall(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value)), Ct);
}
