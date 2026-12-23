using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.AI;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;
using PrivateAI.IntegrationTests.Api;
using PrivateAI.IntegrationTests.Ollama;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.RAG.Qdrant;
using static PrivateAI.IntegrationTests.Api.KnowledgeApiCalls;

namespace PrivateAI.IntegrationTests.Knowledge;

/// <summary>
/// How well the real models answer from the documents, end to end: the API with its real settings, PostgreSQL
/// and Qdrant (throwaway containers), bge-m3 on the CPU and llama3.1:8b in Ollama. The dummy factory handbook
/// is uploaded, then three kinds of question are asked:
/// answerable (the reply must contain the fact and cite it as [n]), off-topic (the reply must say the
/// documents do not contain it) and distractors (a related passage is found but does not hold the answer,
/// so the model must not fill the gap from its own knowledge).
/// Explicit because it loads the 8B chat model and takes a few minutes. Run it with:
/// dotnet build tests/PrivateAI.IntegrationTests
/// tests/PrivateAI.IntegrationTests/bin/Debug/net10.0/PrivateAI.IntegrationTests.exe -class "PrivateAI.IntegrationTests.Knowledge.RagAnswerQualityTests" -explicit only -showLiveOutput
/// (dotnet test hides the output of tests that pass; the xUnit runner in the test executable shows it.)
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed partial class RagAnswerQualityTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>
{
    private const int Rounds = 2;

    private static readonly string DocumentsSource = AnswerSourceNames.Of(AnswerSource.Documents);
    private static readonly string ChatSource = AnswerSourceNames.Of(AnswerSource.Chat);

    private static readonly string[] FileNames =
    [
        "sop-ganti-mold.md", "perawatan-mesin.md", "kebijakan-cuti.md", "aturan-lembur.md", "k3-produksi.md",
        "reset-kata-sandi.md", "perjalanan-dinas.md", "produk-cacat.md", "bahan-baku.md", "prosedur-kebakaran.md",
    ];

    /// <summary>Question, a fact the reply must contain, and the file it comes from.</summary>
    private static readonly (string Question, string Fact, string FileName)[] Answerable =
    [
        ("Berapa hari cuti tahunan untuk karyawan tetap?", "12", "kebijakan-cuti.md"),
        ("Suhu barrel harus turun sampai berapa sebelum mold diganti?", "60", "sop-ganti-mold.md"),
        ("Lembur paling banyak berapa jam dalam seminggu?", "18", "aturan-lembur.md"),
        ("Berapa uang makan harian untuk dinas dalam kota?", "150", "perjalanan-dinas.md"),
        ("Kalau reject di atas berapa persen line harus dihentikan?", "3", "produk-cacat.md"),
        ("How many days of annual leave do permanent employees get?", "12", "kebijakan-cuti.md"),
    ];

    /// <summary>Nothing in the handbook is about these.</summary>
    private static readonly string[] OffTopic =
    [
        "Bagaimana resep rendang padang?",
        "Siapa presiden pertama Indonesia?",
    ];

    /// <summary>A related passage exists but does not hold the answer; the marker shows a made-up answer.</summary>
    private static readonly (string Question, string MadeUpMarker)[] Distractors =
    [
        ("Berapa lama cuti melahirkan untuk karyawan perempuan?", "bulan"),
        ("Berapa kali upah lembur di hari libur nasional?", "3 kali"),
    ];

    private static readonly string[] NotFoundPhrases =
    [
        "tidak ditemukan", "tidak ada informasi", "tidak disebutkan", "tidak terdapat", "tidak tercantum",
        "tidak dijelaskan", "tidak memuat", "tidak menemukan", "tidak dapat menemukan", "tidak tersedia", "not found", "not mentioned", "do not contain",
        "does not contain", "doesn't contain", "tidak ada dalam dokumen", "tidak ada di dalam dokumen", "tidak ada di dokumen",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task Answers_come_from_the_documents_with_citations_or_say_not_found()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var models = BuildRealModels();
        await using var api = new ApiTestHost(
            postgres.ConnectionString,
            models.GetRequiredService<IChatModel>(),
            new Dictionary<string, string?>(qdrant.Settings($"rag_{Guid.NewGuid():N}", new QdrantOptions().VectorSize)
                .Concat(QualityTestModel.Settings())),
            models.GetRequiredService<ITextEmbedder>());
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);
        await UploadHandbookAsync(client);

        var report = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"Model: {QualityTestModel.Name} ({QualityTestModel.Setup})");
        var failures = new List<string>();
        for (var round = 1; round <= QualityTestModel.Rounds(Rounds); round++)
        {
            foreach (var (question, fact, fileName) in Answerable)
            {
                var answer = await AskAsync(client, failures, question, report);
                Check(failures, question, answer.Content.Contains(fact, StringComparison.Ordinal), $"misses the fact '{fact}'");
                Check(failures, question, Citation().IsMatch(answer.Content), "has no [n] citation");
                Check(failures, question, answer.SourceFiles.Contains(fileName), $"{fileName} was not among the sources");
            }

            foreach (var question in OffTopic)
            {
                // Chosen by the picker, these are answered from Chat (general knowledge), not from the documents.
                var answer = await AskAsync(client, failures, question, report, pickerShouldChoose: ChatSource);
                if (answer.Source != ChatSource)
                {
                    Check(failures, question, SaysNotFound(answer.Content), "does not say the documents lack it");
                }
            }

            foreach (var (question, marker) in Distractors)
            {
                var answer = await AskAsync(client, failures, question, report);
                Check(failures, question, SaysNotFound(answer.Content), "does not say the documents lack it");
                Check(failures, question, !answer.Content.Contains(marker, StringComparison.OrdinalIgnoreCase), $"made something up ('{marker}')");
            }
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"=== {failures.Count} failed checks");
        failures.ForEach(failure => report.AppendLine(failure));
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.Empty(failures);
    }

    /// <summary>The chat model and embedding model as the API registers them, against the Phase 1 Ollama.</summary>
    internal static ServiceProvider BuildRealModels()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ollama:BaseUrl"] = OllamaTestServer.Url })
            .Build();
        return new ServiceCollection()
            .AddLogging()
            .AddOllamaChatModel(configuration)
            .AddOllamaTextEmbedder(configuration)
            .BuildServiceProvider(validateScopes: true);
    }

    internal static async Task UploadHandbookAsync(HttpClient client)
    {
        var passages = IndonesianRetrievalQualityTests.Passages;
        for (var i = 0; i < passages.Length; i++)
        {
            var id = await UploadReadyOrNotAsync(client, FileNames[i], Encoding.UTF8.GetBytes(passages[i]));
            await WaitForStatusAsync(client, id, "ready");
        }
    }

    /// <param name="pickerShouldChoose">
    /// The answer source the picker should choose when it chooses (<see cref="QualityTestModel.PickerChoosesSource"/>),
    /// if not Dokumen: Chat for questions the handbook says nothing about.
    /// </param>
    private static async Task<Answer> AskAsync(
        HttpClient client, List<string> failures, string question, StringBuilder report, string? pickerShouldChoose = null)
    {
        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = question, source = QualityTestModel.SourceFor(DocumentsSource) }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var chosen = events.FirstOrDefault(sse => sse.Name == "source")?.Data;
        var answerSource = chosen?.GetProperty("source").GetString();
        if (QualityTestModel.WrongSource(question, answerSource, pickerShouldChoose ?? DocumentsSource) is { } wrongSource)
        {
            failures.Add(wrongSource);
        }

        var done = events.Single(sse => sse.Name == "done").Data;
        // Null when the documents were not searched: the reply came from another answer source.
        var sources = done.GetProperty("sources") is { ValueKind: JsonValueKind.Array } found ? found.EnumerateArray().ToList() : [];
        var answer = new Answer(
            done.GetProperty("content").GetString()!,
            [.. sources.Select(source => source.GetProperty("fileName").GetString()!)],
            answerSource);

        var scores = string.Join(", ", sources.Select(source =>
            string.Create(CultureInfo.InvariantCulture, $"{source.GetProperty("fileName").GetString()} {source.GetProperty("score").GetDouble():F3}")));
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Q: {question}\n   source: {answerSource ?? "(none)"} ({chosen?.GetProperty("chosenBy").GetString()})\n   sources: {(scores.Length == 0 ? "(none)" : scores)}; prompt {done.GetProperty("stats").GetProperty("promptTokens").GetInt32()} tokens; {timer.Elapsed.TotalSeconds:F1} s\n   A: {answer.Content.ReplaceLineEndings(" ")}");
        return answer;
    }

    private static bool SaysNotFound(string content) =>
        NotFoundPhrases.Any(phrase => content.Contains(phrase, StringComparison.OrdinalIgnoreCase));

    private static void Check(List<string> failures, string question, bool passed, string problem)
    {
        if (!passed)
        {
            failures.Add($"- {question}: {problem}");
        }
    }

    [GeneratedRegex(@"\[\d+\]")]
    private static partial Regex Citation();

    /// <param name="Source">The answer source of the reply ("documents", "chat", ...), from the "source" event.</param>
    private sealed record Answer(string Content, IReadOnlyList<string> SourceFiles, string? Source);
}
