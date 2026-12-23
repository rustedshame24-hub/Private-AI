using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;
using PrivateAI.IntegrationTests.Api;
using PrivateAI.IntegrationTests.Attendance;
using PrivateAI.IntegrationTests.Knowledge;
using PrivateAI.IntegrationTests.Ollama;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.RAG.Qdrant;

namespace PrivateAI.IntegrationTests.Chat;

/// <summary>
/// The scenarios of docs/plans/2026-12-23-answer-source-picker-design.md (section 5) end to end: the API with its
/// real settings, PostgreSQL and Qdrant (throwaway containers), the dummy HR API (mocks/MockHrApi), bge-m3 and the
/// chat model in Ollama. No question names its answer source, so the picker chooses it from the message, the
/// answer source of the reply before it (saved in the database) and whether a document is ready. Each scenario
/// checks the source chosen and that the reply used it: a tool call for Absensi and Karyawan, passages for
/// Dokumen, neither for Chat. "Today" is Saturday 19 December 2026, the day after the dummy attendance data.
/// Explicit because it needs the dummy HR API running and loads the chat and embedding models. Run it with:
/// dotnet run --project mocks/MockHrApi   (in another terminal)
/// dotnet build tests/PrivateAI.IntegrationTests
/// tests/PrivateAI.IntegrationTests/bin/Debug/net10.0/PrivateAI.IntegrationTests.exe -class "PrivateAI.IntegrationTests.Chat.AnswerSourceScenarioQualityTests" -explicit only -showLiveOutput
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class AnswerSourceScenarioQualityTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>
{
    private const string AttendanceQuestion = "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026";
    private const string EmployeesQuestion = "berapa karyawan per departemen?";
    private const string AnnualLeave = "berapa hari cuti tahunan untuk karyawan tetap?";

    private static readonly DateTimeOffset Today = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    /// <summary>S4: before any document is ready, Dokumen is not offered.</summary>
    private static readonly Scenario WithoutDocuments = new("S4", AnswerSource.Chat, AnnualLeave);

    /// <summary>The other scenarios, with the handbook ready. Before is asked first, naming its own source.</summary>
    private static readonly Scenario[] Scenarios =
    [
        new("S1", AnswerSource.Chat, "halo, apa kabar?"),
        new("S2", AnswerSource.Chat, "buatkan email izin sakit yang sopan"),
        new("S3", AnswerSource.Documents, AnnualLeave),
        new("S5", AnswerSource.Attendance, "siapa yang cuti minggu lalu?"),
        new("S6", AnswerSource.Employees, "berapa karyawan di departemen Gudang?"),
        new("S7", AnswerSource.Attendance, "berapa orang yang tidak hadir di Gudang bulan ini?"),
        new("S8", AnswerSource.Attendance, "bikin pie", AnswerSource.Attendance),
        new("S9", AnswerSource.Employees, "kalau umurnya?", AnswerSource.Employees),
        new("S10", AnswerSource.Chat, "terima kasih", AnswerSource.Attendance),
        new("S11", AnswerSource.Documents, "berapa hari cuti tahunan?", AnswerSource.Attendance),
        new("S12", AnswerSource.Employees, "siapa yang paling lama bekerja?", AnswerSource.Attendance),
        new("S13", AnswerSource.Attendance, "ada pilihan chart apa aja?", AnswerSource.Attendance),
        // Plain chat knows what else can be asked and that charts are pie or bar (ChatCapabilities).
        new("S14", AnswerSource.Chat, "ada pilihan chart apa aja?", Says: ["absensi/attendance/kehadiran", "karyawan/employee/pegawai", "pie", "bar"], NeverSays: ["line chart", "histogram", "grafik garis", "diagram garis"]),
        new("S15", AnswerSource.Employees, "data karyawan K-002 dan absensinya"),
        new("S16", AnswerSource.Documents, "Suhu barrel harus turun sampai berapa sebelum mold diganti?"),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task The_picker_chooses_the_answer_source_of_every_scenario_and_the_reply_uses_it()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        await AttendanceAnswerQualityTests.SkipUnlessHrApiRunsAsync();
        // Its own database: S4 needs one without a ready document, and the handbook uploaded here would make
        // RagAnswerQualityTests' upload of the same files a duplicate.
        var database = (await postgres.CreateIsolatedDatabaseAsync(Ct))!;
        using var models = RagAnswerQualityTests.BuildRealModels();
        await using var api = new ApiTestHost(
            database,
            models.GetRequiredService<IChatModel>(),
            new Dictionary<string, string?>(qdrant.Settings($"picker_{Guid.NewGuid():N}", new QdrantOptions().VectorSize)
                .Concat(QualityTestModel.Settings())),
            models.GetRequiredService<ITextEmbedder>(),
            services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new AttendanceAnswerQualityTests.FixedClock(Today));
            });
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);

        var report = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"Model: {QualityTestModel.Name} ({QualityTestModel.Setup})");
        var failures = new List<string>();
        await AskScenarioAsync(client, WithoutDocuments, report, failures);
        await RagAnswerQualityTests.UploadHandbookAsync(client);
        foreach (var scenario in Scenarios)
        {
            await AskScenarioAsync(client, scenario, report, failures);
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"=== {failures.Count} failed checks");
        failures.ForEach(failure => report.AppendLine(failure));
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.Empty(failures);
    }

    private static async Task AskScenarioAsync(HttpClient client, Scenario scenario, StringBuilder report, List<string> failures)
    {
        Guid? conversationId = null;
        if (scenario.Before is { } before)
        {
            var question = before == AnswerSource.Attendance ? AttendanceQuestion : EmployeesQuestion;
            conversationId = (await AskAsync(client, question, AnswerSourceNames.Of(before), conversationId: null, report)).ConversationId;
        }

        var reply = await AskAsync(client, scenario.Message, AnswerSourceNames.Auto, conversationId, report);
        var name = $"{scenario.Id} {scenario.Message}";
        var expected = AnswerSourceNames.Of(scenario.Expected);
        Check(failures, name, reply.Error is null, $"ended with an error: {reply.Error}");
        Check(failures, name, reply.Source == expected, $"answered from {reply.Source ?? "(no source)"} instead of {expected}");
        if (reply.Source != expected)
        {
            return;
        }

        switch (scenario.Expected)
        {
            case AnswerSource.Chat:
                Check(failures, name, reply.ToolCalls == 0 && reply.Passages == 0, "used data in a Chat reply");
                Check(failures, name, !string.IsNullOrWhiteSpace(reply.Content), "gave no answer");
                CheckWords(failures, name, reply.Content, scenario);
                break;
            case AnswerSource.Documents:
                Check(failures, name, reply.Passages > 0, "found no passage in the handbook");
                break;
            case AnswerSource.Attendance or AnswerSource.Employees:
                Check(failures, name, reply.SucceededToolCalls > 0, "no tool call that succeeded");
                break;
        }
    }

    private static async Task<Reply> AskAsync(HttpClient client, string message, string source, Guid? conversationId, StringBuilder report)
    {
        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync("/api/chat", new { conversationId, message, source }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var chosen = events.FirstOrDefault(sse => sse.Name == "source")?.Data;
        var toolCalls = events.Where(sse => sse.Name == "toolCall").Select(sse => sse.Data).ToList();
        var done = events.FirstOrDefault(sse => sse.Name == "done")?.Data;
        var passages = done?.GetProperty("sources") is { ValueKind: JsonValueKind.Array } found ? found.GetArrayLength() : 0;
        var reply = new Reply(
            events.First(sse => sse.Name == "conversation").Data.GetProperty("conversationId").GetGuid(),
            chosen?.GetProperty("source").GetString(),
            done?.GetProperty("content").GetString() ?? "",
            toolCalls.Count,
            toolCalls.Count(call => call.GetProperty("succeeded").GetBoolean()),
            passages,
            events.FirstOrDefault(sse => sse.Name == "error")?.Data.ToString());

        var tools = string.Join(", ", toolCalls.Select(call => call.GetProperty("name").GetString()));
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Q: {(conversationId is null ? "" : "(same conversation) ")}{message}  [{source}]  ({timer.Elapsed.TotalSeconds:F1} s)\n"
            + $"   source: {reply.Source ?? "(none)"} ({chosen?.GetProperty("chosenBy").GetString()}); tools: {(tools.Length == 0 ? "(none)" : tools)}; passages: {passages}\n"
            + $"   A: {(reply.Error is { } error ? $"(error: {error})" : reply.Content.ReplaceLineEndings(" "))}");
        return reply;
    }

    private static void CheckWords(List<string> failures, string name, string content, Scenario scenario)
    {
        foreach (var word in scenario.Says ?? [])
        {
            Check(failures, name, word.Split('/').Any(either => content.Contains(either, StringComparison.OrdinalIgnoreCase)), $"does not say {word}");
        }

        foreach (var word in scenario.NeverSays ?? [])
        {
            Check(failures, name, !content.Contains(word, StringComparison.OrdinalIgnoreCase), $"says {word}");
        }
    }

    private static void Check(List<string> failures, string scenario, bool passed, string problem)
    {
        if (!passed)
        {
            failures.Add($"- {scenario}: {problem}");
        }
    }

    /// <param name="Expected">The answer source the picker should choose.</param>
    /// <param name="Before">The answer source of the question asked first in the same conversation, if any.</param>
    /// <param name="Says">Words a plain chat reply must contain; "a/b" accepts either.</param>
    /// <param name="NeverSays">Words a plain chat reply must not contain.</param>
    private sealed record Scenario(
        string Id, AnswerSource Expected, string Message, AnswerSource? Before = null, string[]? Says = null, string[]? NeverSays = null);

    private sealed record Reply(
        Guid ConversationId, string? Source, string Content, int ToolCalls, int SucceededToolCalls, int Passages, string? Error);
}
