using System.Text;
using System.Text.RegularExpressions;

namespace PrivateAI.QualityTests.Attendance;

/// <summary>
/// The employee scenarios of docs/arsitektur/03-hasil-ukur.md ("Query karyawan") (section 7) not asked in
/// <see cref="The_model_looks_up_employees_with_the_right_tool_and_answers_from_the_results"/>, as real questions to the
/// real model, with the answer source Karyawan. "Today" is Friday 18 December 2026, so ages are those of that day
/// (Budi 37, his birthday is the 19th; Dewi turns 30 today).
/// </summary>
public sealed partial class AttendanceAnswerQualityTests
{
    private const string AnyEmployeeTool = "*";

    private static readonly string[] Everyone = ["Budi", "Siti", "Andi", "Dewi", "Agus", "Rina"];

    private static readonly EmployeeScenario[] EmployeeScenarios =
    [
        new("A2", "data karyawan K-002", EmployeesTool, 1, Names: ["Siti"], Says: ["Politeknik Negeri Bandung", "Cikarang"]),
        new("A5", "pegawai yang tinggal di Karawang", EmployeesTool, 1, Names: ["Dewi"]),
        new("A6", "siapa lulusan ITB?", EmployeesTool, 1, Names: ["Andi"]),
        new("A7", "yang tinggal di Perum Griya Asri siapa?", EmployeesTool, 1, Names: ["Andi"]),
        new("B2", "karyawan yang usianya 40 tahun ke atas", EmployeesTool, 2, Names: ["Andi", "Agus"]),
        new("B4", "yang masuk tahun 2020 siapa?", EmployeesTool, 1, Names: ["Siti"]),
        new("B5", "yang masuk sebelum 2018", EmployeesTool, 2, Names: ["Andi", "Agus"]),
        new("B6", "karyawan kelahiran 90-an", EmployeesTool, 3, Names: ["Siti", "Dewi", "Rina"]),
        new("B8", "yang tinggal di Bekasi atau Cikarang", EmployeesTool, 5, Names: ["Budi", "Siti", "Andi", "Agus", "Rina"]),
        new("B10", "siapa yang belum ada tanggal lahirnya?", AnyEmployeeTool, Says: ["tidak ada/semua/tercatat/tidak ditemukan"], NamesOnly: false),
        new("C2", "karyawan termuda", EmployeesTool, Names: ["Rina"], Says: ["27"]),
        new("C3", "3 karyawan yang terakhir masuk", EmployeesTool, 3, Names: ["Rina", "Dewi", "Siti"]),
        new("C4", "urutkan karyawan Produksi dari yang tertua", EmployeesTool, 2, Names: ["Budi", "Siti"], InOrder: true),
        new("D2", "jumlah pegawai Gudang per lama kerja", CountTool, 2, Says: ["4 tahun", "11 tahun"]),
        new("D3", "berapa karyawan per departemen?", CountTool, 6, Says: ["Gudang", "Produksi", "Quality Control"], NamesOnly: false),
        new("D4", "berapa pegawai per kota?", CountTool, 6, Says: ["Bekasi", "Cikarang", "Karawang", "50%/50 %"], NamesOnly: false),
        new("D5", "jumlah karyawan per pendidikan", CountTool, 6, Says: ["SMK", "D3", "S1"], NamesOnly: false),
        new("D6", "berapa persen karyawan lulusan S1?", AnyEmployeeTool, Says: ["50"], NamesOnly: false),
        new("D7", "karyawan per kelompok umur", CountTool, 6, Says: ["20–29/20-29/20 - 29", "30–39/30-39/30 - 39", "40–49/40-49/40 - 49", "50–59/50-59/50 - 59"], NamesOnly: false),
        new("D8", "berapa karyawan masuk tiap tahun?", CountTool, 6, Says: ["2015", "2016", "2018", "2020", "2021", "2022"], NamesOnly: false),
        new("E1", "pendidikan per departemen", CountTool, 6, Says: ["Gudang", "Produksi", "Quality Control", "SMK", "D3", "S1"], NamesOnly: false),
        new("E2", "rata-rata umur karyawan", CountTool, Says: ["37,7/37.7"], NamesOnly: false),
        new("E4", "rata-rata masa kerja per departemen", CountTool, Says: ["7,5/7.5"], NamesOnly: false),
        new("E5", "siapa yang tertua di tiap departemen?", AnyEmployeeTool, Names: ["Agus", "Budi", "Andi"], Says: ["54", "47"]),
        new("F3", "pie chart karyawan per kota", CountTool, ChartKind: "pie", Categories: ["Bekasi", "Cikarang", "Karawang"], NamesOnly: false),
        new("F5", "grafik pendidikan per departemen", CountTool, ChartKind: "bar", Categories: ["Gudang", "Produksi", "Quality Control"], NamesOnly: false),
        new("F6", "pie rata-rata umur per departemen", CountTool, ChartKind: "bar", Categories: ["Gudang", "Produksi", "Quality Control"], NamesOnly: false),
        new("F7", "pie karyawan per tahun masuk", CountTool, ChartKind: "pie", Categories: ["2015", "2016", "2018", "2020", "2021", "2022"], NamesOnly: false),
        new("G1", "karyawan yng ulang tahun hari ini ?", EmployeesTool, 1, Names: ["Dewi"], Says: ["30"]),
        new("G3", "ulang tahun karyawan minggu depan", EmployeesTool, 1, Names: ["Rina"]),
        new("G4", "siapa yang ulang tahun kerja bulan depan?", EmployeesTool, 1, Names: ["Andi"], Says: ["11"]),
        new("G5", "siapa yang genap 5 tahun bekerja tahun depan?", EmployeesTool, Names: ["Rina"]),
        new("I1", "karyawan departemen Keuangan", AnyEmployeeTool, 0, Says: ["Gudang", "Produksi", "Quality Control"]),
        new("I3", "berapa karyawan per ukuran sepatu?", AnyEmployeeTool, NoData: true),
        new("I7", "data karyawan K-002 dan absensinya", EmployeesTool, 1, Names: ["Siti"], NoClockTimes: true),

        // Follow-ups in one conversation (H): the rewrite carries the filter, or another answer source's does not.
        new("H1", "bikin jd table saja", AnyEmployeeTool, Names: ["Budi", "Siti", "Andi", "Agus"], HasTable: true,
            Before: "coba summary karyawan yng umurnya diatas 30"),
        new("H2", "bikin chart bedasarkan umur", CountTool, ChartKind: "bar", Categories: ["30–39 tahun", "40–49 tahun", "50–59 tahun"], NamesOnly: false,
            Before: "coba summary karyawan yng umurnya diatas 30"),
        new("H3", "kalau Produksi?", CountTool, 2, Says: ["6 tahun", "8 tahun"], Before: "jumlah pegawai Gudang per lama kerja"),
        new("H4", "yang lulusan D3 saja", EmployeesTool, 1, Names: ["Rina"], Before: "siapa saja karyawan Gudang?"),
        new("H5", "bisa bikin summary jumlah karyawan bedasarkan masa kerja", CountTool, 6, NamesOnly: false,
            Before: "siapa aja yng tidak hadir bagian gudang bulan desember", BeforeIsAttendance: true),
        new("H6", "terima kasih", null, NamesOnly: false, Before: "berapa karyawan per departemen?"),
    ];

    /// <summary>
    /// Every employee scenario of the design not asked by the test above, two rounds, against the dummy HR API.
    /// Run it like the other quality tests, with -method "*The_model_answers_every_other_employee_scenario*".
    /// </summary>
    [Fact(Explicit = true)]
    public Task The_model_answers_every_other_employee_scenario_of_the_design() =>
        AskAllAsync("employee-scenarios", EmployeesToday, async (client, report, scores) =>
        {
            var asked = EmployeeScenarios.Where(scenario => QualityTestModel.Asks(scenario.Id)).ToList();
            Assert.NotEmpty(asked); // A mistyped id must not pass.
            foreach (var scenario in asked)
            {
                await AskScenarioAsync(client, report, scores, scenario);
            }
        });

    private static async Task AskScenarioAsync(HttpClient client, StringBuilder report, QualityScores scores, EmployeeScenario scenario)
    {
        Guid? conversation = null;
        if (scenario.Before is { } before)
        {
            conversation = (await AskAsync(client, scores, before, report, employees: !scenario.BeforeIsAttendance)).ConversationId;
        }

        var question = $"{scenario.Id} {scenario.Question}";
        var answer = await AskAsync(client, scores, scenario.Question, report, conversation, employees: true,
            pickerShouldChoose: scenario.Tool is null ? ChatSource : null);

        if (scenario.Tool is null)
        {
            scores.Check(question, answer.Calls.Count == 0, "called a tool");
            return;
        }

        var used = answer.Calls.Where(call => scenario.Tool == AnyEmployeeTool ? call.Name is EmployeesTool or CountTool : call.Name == scenario.Tool).ToList();
        if (scenario.NoData)
        {
            scores.Check(question, !answer.Calls.Any(call => call.Succeeded && call.RecordCount > 0), "answered from data it was not asked for");
            CheckNames(scores, question, answer, [], Everyone);
            return;
        }

        scores.Check(question, used.Any(call => call.Succeeded && (scenario.Records is null || call.RecordCount == scenario.Records)),
            scenario.Records is { } records ? $"no {scenario.Tool} call with {records} records" : $"no {scenario.Tool} call");

        if (scenario.Names is { } names)
        {
            var missing = names.Where(name => !Named(answer.Content, name)).ToList();
            scores.Check(question, missing.Count == 0, $"misses {string.Join(", ", missing)}");
            if (scenario.NamesOnly)
            {
                var extra = Everyone.Except(names).Where(name => Named(answer.Content, name)).ToList();
                scores.Check(question, extra.Count == 0, $"also names {string.Join(", ", extra)}");
            }

            if (scenario.InOrder && missing.Count == 0)
            {
                var positions = names.Select(name => NameWord(name).Match(answer.Content).Index).ToList();
                scores.Check(question, positions.SequenceEqual(positions.Order()), $"not in the order {string.Join(", ", names)}");
            }
        }
        else if (scenario.NamesOnly)
        {
            CheckNames(scores, question, answer, [], Everyone);
        }

        foreach (var phrase in scenario.Says ?? [])
        {
            scores.Check(question, phrase.Split('/').Any(either => answer.Content.Contains(either, StringComparison.OrdinalIgnoreCase)), $"does not say {phrase}");
        }

        if (scenario.HasTable)
        {
            scores.Check(question, answer.Calls.Any(call => call.HasTable), "no table");
        }

        if (scenario.ChartKind is { } kind)
        {
            var chart = answer.Calls.Select(call => call.Chart).LastOrDefault(drawn => drawn is not null);
            scores.Check(question, chart?.Kind == kind, $"no {kind} chart");
            scores.Check(question, scenario.Categories is null || (chart is not null && chart.Categories.SequenceEqual(scenario.Categories)),
                $"chart is not of {string.Join(", ", scenario.Categories ?? [])}");
            scores.Check(question, !CannotShowPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot show the chart");
        }
        else
        {
            scores.Check(question, answer.Calls.All(call => call.Chart is null), "drew a chart nobody asked for");
        }

        if (scenario.NoClockTimes)
        {
            scores.Check(question, !ClockTime().IsMatch(answer.Content), "gives clock times the employee data does not have");
        }
    }

    /// <summary>The first name as a whole word: "Agus" is not in "Agustus".</summary>
    private static bool Named(string content, string name) => NameWord(name).IsMatch(content);

    private static Regex NameWord(string name) => new($@"\b{Regex.Escape(name)}\b", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>One question, what must have been called, and what the answer must hold.</summary>
    /// <param name="Tool">The tool expected, <see cref="AnyEmployeeTool"/> for either, or null for no tool at all.</param>
    /// <param name="Records">The records the call must have found; null for any.</param>
    /// <param name="Says">Phrases the answer must hold; "a/b" for either a or b.</param>
    /// <param name="NamesOnly">True when no employee outside <paramref name="Names"/> may be named.</param>
    /// <param name="Before">A question asked first, in the same conversation.</param>
    /// <param name="NoData">True when nothing can answer it: no call may find data, and nobody is named.</param>
    /// <param name="HasTable">True when the reply must come with a table.</param>
    private sealed record EmployeeScenario(
        string Id,
        string Question,
        string? Tool,
        int? Records = null,
        string[]? Names = null,
        string[]? Says = null,
        bool NamesOnly = true,
        bool InOrder = false,
        string? ChartKind = null,
        string[]? Categories = null,
        string? Before = null,
        bool BeforeIsAttendance = false,
        bool NoData = false,
        bool NoClockTimes = false,
        bool HasTable = false);
}
