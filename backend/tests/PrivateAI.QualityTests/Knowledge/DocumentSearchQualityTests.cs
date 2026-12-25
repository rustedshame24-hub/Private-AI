using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.AI;
using PrivateAI.Chat.Application;
using PrivateAI.Knowledge.Application;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.RAG.Qdrant;
using PrivateAI.TestSupport;
using static PrivateAI.TestSupport.KnowledgeApiCalls;

namespace PrivateAI.QualityTests.Knowledge;

/// <summary>
/// How well the document search finds the right passage, through the API's search endpoint with the real index:
/// PostgreSQL and Qdrant (throwaway containers) and bge-m3 on the CPU; no chat model. Besides the factory handbook,
/// it uploads documents that share one template and differ only in a code: a spec sheet per machine (M-01 to M-08)
/// and a report per work order (WO-2026-0129 to WO-2026-0136). Three kinds of question are measured separately:
/// questions that name a code (the right document must come first), questions worded differently from the
/// handbook (the right passage must be among the results the chat uses), and questions nothing is about (no result).
/// Explicit because it loads bge-m3 and embeds every document. Run it with:
/// dotnet build backend/tests/PrivateAI.QualityTests
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Knowledge.DocumentSearchQualityTests" -explicit only -showLiveOutput
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class DocumentSearchQualityTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>
{
    private const string SearchPath = "/api/knowledge/search";

    /// <summary>One spec sheet per machine: the same template, so only the code tells them apart.</summary>
    private static readonly (string Machine, int Tons, int Line, string Pressure, int Nozzle, int Cycle, string Oil)[] Machines =
    [
        ("M-01", 150, 1, "1.200", 210, 22, "ISO VG 32"),
        ("M-02", 180, 1, "1.350", 220, 25, "ISO VG 46"),
        ("M-03", 220, 1, "1.400", 215, 30, "ISO VG 46"),
        ("M-04", 250, 2, "1.500", 225, 27, "ISO VG 68"),
        ("M-05", 350, 2, "1.450", 230, 28, "ISO VG 46"),
        ("M-06", 280, 2, "1.380", 235, 33, "ISO VG 32"),
        ("M-07", 120, 3, "1.100", 205, 19, "ISO VG 68"),
        ("M-08", 450, 3, "1.600", 240, 36, "ISO VG 46"),
    ];

    /// <summary>One report per work order, the same template; the part number appears in one report only.</summary>
    private static readonly (string WorkOrder, string Machine, string Cause, string Part, int Hours, string Shift)[] WorkOrders =
    [
        ("WO-2026-0129", "M-01", "heater barrel zona 2 putus", "HT-2210", 4, "A"),
        ("WO-2026-0130", "M-04", "sensor suhu mold memberi nilai salah", "TS-1180", 2, "B"),
        ("WO-2026-0131", "M-02", "seal silinder clamp bocor sehingga oli hidrolik menetes", "HX-4410", 3, "C"),
        ("WO-2026-0132", "M-06", "screw tersumbat material yang terbakar", "SC-7702", 6, "A"),
        ("WO-2026-0133", "M-08", "pompa hidrolik berisik dan tekanan turun", "HP-3305", 8, "B"),
        ("WO-2026-0134", "M-05", "nozzle retak karena benturan saat ganti mold", "NZ-5520", 5, "C"),
        ("WO-2026-0135", "M-03", "limit switch pintu pengaman tidak terbaca", "LS-0907", 1, "A"),
        ("WO-2026-0136", "M-07", "selang air pendingin mold bocor", "WH-6613", 2, "B"),
    ];

    /// <summary>A question that names a code, and the file that must come first.</summary>
    private static readonly (string Question, string FileName)[] CodeQuestions =
    [
        ("Berapa tekanan injeksi maksimal mesin M-05?", SpecFile("M-05")),
        ("Waktu siklus standar M-02 berapa detik?", SpecFile("M-02")),
        ("Mesin M-07 kapasitasnya berapa ton?", SpecFile("M-07")),
        ("Suhu nozzle M-03 berapa?", SpecFile("M-03")),
        ("M-08 pakai oli hidrolik apa?", SpecFile("M-08")),
        ("Apa penyebab WO-2026-0134?", ReportFile("WO-2026-0134")),
        ("WO-2026-0131 ditangani berapa jam?", ReportFile("WO-2026-0131")),
        ("Shift mana yang menangani WO-2026-0136?", ReportFile("WO-2026-0136")),
        ("Part HX-4410 dipakai untuk perbaikan apa?", ReportFile("WO-2026-0131")),
        ("Kerusakan apa yang perbaikannya memakai part NZ-5520?", ReportFile("WO-2026-0134")),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task The_search_finds_the_document_a_code_names_and_the_passage_a_question_means()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var models = RagAnswerQualityTests.BuildRealModels();
        await using var api = new ApiTestHost(
            postgres.ConnectionString,
            models.GetRequiredService<IChatModel>(),
            qdrant.Settings($"search_{Guid.NewGuid():N}", new QdrantOptions().VectorSize),
            models.GetRequiredService<ITextEmbedder>());
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);
        await RagAnswerQualityTests.UploadHandbookAsync(client);
        foreach (var (fileName, text) in CodedDocuments())
        {
            var id = await UploadReadyOrNotAsync(client, fileName, Encoding.UTF8.GetBytes(text));
            await WaitForStatusAsync(client, id, "ready");
        }

        var report = new StringBuilder();
        var failures = new List<string>();

        report.AppendLine("=== Questions that name a code (the document must come first)");
        var codeFirst = 0;
        foreach (var (question, fileName) in CodeQuestions)
        {
            var found = await SearchAsync(client, question, report);
            var rank = found.FindIndex(hit => hit.FileName == fileName) + 1;
            codeFirst += rank == 1 ? 1 : 0;
            if (rank != 1)
            {
                failures.Add($"- {question}: {fileName} {(rank == 0 ? "not found" : $"came {Ordinal(rank)}")}");
            }
        }

        report.AppendLine("=== Questions worded differently from the handbook (the passage must be among the results)");
        var meaningFound = 0;
        foreach (var (question, passage) in IndonesianRetrievalQualityTests.Answerable)
        {
            var found = await SearchAsync(client, question, report);
            if (found.Any(hit => hit.FileName == RagAnswerQualityTests.FileNames[passage]))
            {
                meaningFound++;
            }
            else
            {
                failures.Add($"- {question}: the passage was not among the results");
            }
        }

        report.AppendLine("=== Questions nothing is about (no result)");
        var nothingFound = 0;
        foreach (var question in IndonesianRetrievalQualityTests.Unanswerable)
        {
            var found = await SearchAsync(client, question, report);
            if (found.Count == 0)
            {
                nothingFound++;
            }
            else
            {
                failures.Add($"- {question}: found {found.Count} results");
            }
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"=== Code first: {codeFirst}/{CodeQuestions.Length}");
        report.AppendLine(CultureInfo.InvariantCulture, $"=== Meaning found: {meaningFound}/{IndonesianRetrievalQualityTests.Answerable.Length}");
        report.AppendLine(CultureInfo.InvariantCulture, $"=== Nothing found: {nothingFound}/{IndonesianRetrievalQualityTests.Unanswerable.Length}");
        failures.ForEach(failure => report.AppendLine(failure));
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.Empty(failures);
    }

    private static IEnumerable<(string FileName, string Text)> CodedDocuments()
    {
        foreach (var (machine, tons, line, pressure, nozzle, cycle, oil) in Machines)
        {
            yield return (SpecFile(machine), string.Create(CultureInfo.InvariantCulture,
                $"Spesifikasi mesin {machine}: mesin injeksi plastik {tons} ton di Line {line}. Tekanan injeksi maksimal {pressure} bar, suhu nozzle {nozzle} derajat Celsius, dan waktu siklus standar {cycle} detik. Oli hidrolik memakai {oil}; ganti setiap 4.000 jam operasi."));
        }

        foreach (var (workOrder, machine, cause, part, hours, shift) in WorkOrders)
        {
            yield return (ReportFile(workOrder), string.Create(CultureInfo.InvariantCulture,
                $"Laporan perbaikan {workOrder}: mesin {machine} berhenti karena {cause}. Teknisi shift {shift} mengganti part {part}, lalu mesin diuji dan kembali berproduksi setelah {hours} jam."));
        }
    }

    private static string SpecFile(string machine) => $"spesifikasi-{machine.ToLowerInvariant()}.md";

    private static string ReportFile(string workOrder) => $"laporan-{workOrder.ToLowerInvariant()}.md";

    private static string Ordinal(int rank) => rank.ToString(CultureInfo.InvariantCulture) + (rank == 1 ? "st" : rank == 2 ? "nd" : rank == 3 ? "rd" : "th");

    /// <summary>The results the chat would use (the default number), best first, written to the report.</summary>
    private static async Task<List<Hit>> SearchAsync(HttpClient client, string question, StringBuilder report)
    {
        using var response = await client.PostAsJsonAsync(SearchPath, new { query = question }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var results = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("results");
        var hits = results.EnumerateArray()
            .Select(hit => new Hit(hit.GetProperty("fileName").GetString()!, hit.GetProperty("score").GetDouble()))
            .ToList();
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Q: {question}\n   {(hits.Count == 0 ? "(none)" : string.Join(", ", hits.Select(hit => string.Create(CultureInfo.InvariantCulture, $"{hit.FileName} {hit.Score:F3}"))))}");
        return hits;
    }

    private sealed record Hit(string FileName, double Score);
}
