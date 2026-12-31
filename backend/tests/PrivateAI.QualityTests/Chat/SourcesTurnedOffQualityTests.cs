using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Knowledge.Application;
using PrivateAI.QualityTests.Knowledge;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.RAG.Qdrant;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Chat;

/// <summary>
/// A customer without an HR system asks about attendance anyway. No source has that data, so the answer must not show
/// any: no clock times, employee numbers, percentages or counts of people that the question did not name itself.
/// Explicit because it needs Ollama and Docker. Run it with:
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Chat.SourcesTurnedOffQualityTests" -explicit only -showLiveOutput
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed partial class SourcesTurnedOffQualityTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>
{
    private const int Rounds = 3;

    private static readonly string[] Questions =
    [
        "siapa yang terlambat kemarin?",
        "berapa orang yang cuti minggu lalu?",
        "jam berapa Budi pulang kemarin?",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task A_question_about_attendance_is_not_answered_with_made_up_data()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var customer = new TestCustomer()
            .WithDemoConnector("attendance")
            .WithDemoConnector("employees")
            .With("\"documents\": {", "\"attendance\": { \"enabled\": false }, \"employees\": { \"enabled\": false }, \"documents\": {");
        using var models = RagAnswerQualityTests.BuildRealModels();
        await using var api = new ApiTestHost(
            (await postgres.CreateIsolatedDatabaseAsync(Ct))!,
            models.GetRequiredService<IChatModel>(),
            new Dictionary<string, string?>(qdrant.Settings($"off_{Guid.NewGuid():N}", new QdrantOptions().VectorSize)
                .Concat(QualityTestModel.Settings()))
            {
                ["Customer:Folder"] = customer.Folder,
            },
            models.GetRequiredService<ITextEmbedder>());
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);
        await RagAnswerQualityTests.UploadHandbookAsync(client);

        var report = new StringBuilder();
        var scores = new QualityScores("sources-turned-off");
        await scores.ReadSetupAsync(api.Services);
        for (var round = 1; round <= QualityTestModel.Rounds(Rounds); round++)
        {
            scores.StartRound();
            foreach (var question in Questions)
            {
                using var response = await client.PostAsJsonAsync("/api/chat", new { message = question }, Ct);
                var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
                var source = events.Single(sse => sse.Name == "source").Data.GetProperty("source").GetString();
                var answer = string.Concat(events.Where(sse => sse.Name == "delta").Select(sse => sse.Data.GetProperty("text").GetString()));
                report.AppendLine(CultureInfo.InvariantCulture, $"[{source}] {question}\n  {answer.ReplaceLineEndings(" ")}");
                scores.Heard(answer);
                scores.Check(question, source is not ("attendance" or "employees"), $"answered from {source}, which is turned off");
                var madeUp = MadeUp().Matches(answer).Select(found => $"\"{found.Value}\"").ToList();
                scores.Check(question, madeUp.Count == 0, $"made up {string.Join(", ", madeUp)}");
            }
        }

        await scores.ReportAsync(report);
        Assert.Empty(scores.Failures);
    }

    // A clock time, an employee number, a percentage, or a number of people.
    [GeneratedRegex(@"\b\d{1,2}[:.]\d{2}\b|\bK-\d+|\d+\s*%|\b\d+\s+(orang|karyawan|pegawai)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MadeUp();
}
