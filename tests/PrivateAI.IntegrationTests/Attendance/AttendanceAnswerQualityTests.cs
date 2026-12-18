using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.AI;
using PrivateAI.Application.Chat;
using PrivateAI.IntegrationTests.Api;
using PrivateAI.IntegrationTests.Ollama;
using PrivateAI.IntegrationTests.Persistence;

namespace PrivateAI.IntegrationTests.Attendance;

/// <summary>
/// How well llama3.1:8b uses the attendance tools, end to end: the API with its real settings and PostgreSQL
/// (throwaway container), the real HR adapter asking the dummy HR API (mocks/MockHrApi, fictional data) and
/// the model in Ollama. "Today" is fixed at Friday 18 December 2026, the last day of the dummy data.
/// Each question checks which tool the model called with which arguments, and what it answered: the facts
/// from the HR system, "not found" for an employee number that does not exist, and no tool for small talk.
/// The questions are worded differently from the examples in the prompt, so copying an example is not enough.
/// Explicit because it needs the dummy HR API running and loads the 8B model. Run it with:
/// dotnet run --project mocks/MockHrApi   (in another terminal)
/// dotnet build tests/PrivateAI.IntegrationTests
/// tests/PrivateAI.IntegrationTests/bin/Debug/net10.0/PrivateAI.IntegrationTests.exe -class "PrivateAI.IntegrationTests.Attendance.AttendanceAnswerQualityTests" -explicit only -showLiveOutput
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed partial class AttendanceAnswerQualityTests(PostgresFixture postgres)
{
    private const int Rounds = 2;
    private const string HrApiUrl = "http://localhost:5090/";

    private static readonly DateTimeOffset Today = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] NotFoundPhrases =
    [
        "tidak ditemukan", "tidak ada data", "tidak ada catatan", "tidak ada informasi", "tidak menemukan",
        "tidak tersedia", "tidak tercatat", "belum ada data", "no attendance", "not found", "no records",
    ];

    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase) { "", "-", "none", "null", "unknown", "all", "semua" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task The_model_looks_up_attendance_with_the_right_arguments_and_answers_from_the_results()
    {
        postgres.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        await SkipUnlessHrApiRunsAsync();
        using var models = BuildRealChatModel();
        await using var api = new ApiTestHost(
            postgres.ConnectionString,
            models.GetRequiredService<IChatModel>(),
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock(Today));
            });
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);

        var report = new StringBuilder();
        var failures = new List<string>();
        for (var round = 1; round <= Rounds; round++)
        {
            await AskOneDayAsync(client, report, failures);
            await AskWhoWasSickAsync(client, report, failures);
            await AskADepartmentAsync(client, report, failures);
            await AskAnUnknownEmployeeNumberAsync(client, report, failures);
            await AskHowOftenLateAsync(client, report, failures);
            await AskAboutTodayAsync(client, report, failures);
            await SmallTalkAsync(client, report, failures);
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"=== {failures.Count} failed checks");
        failures.ForEach(failure => report.AppendLine(failure));
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.Empty(failures);
    }

    // --- The questions ---

    private static async Task AskOneDayAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Minta data absensi nik K-003 tanggal 15 Desember 2026";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "karyawan", "K-003") && Is(call, "dari", "2026-12-15") && IsOneDay(call)),
            "no lookup of K-003 on 2026-12-15");
        Check(failures, question, answer.Content.Contains("08:40", StringComparison.Ordinal), "misses the clock-in 08:40");
        Check(failures, question, SaysLate(answer.Content), "does not say K-003 was late");
    }

    private static async Task AskWhoWasSickAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Siapa saja yang sakit di minggu pertama Desember 2026?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call =>
                IsLeftOut(call, "karyawan")
                && DateIn(call, "dari", "2026-11-30", "2026-12-01")
                && DateIn(call, "sampai", "2026-12-04", "2026-12-07")),
            "no lookup of everyone over the first week");
        Check(failures, question, answer.Content.Contains("Siti", StringComparison.Ordinal), "misses Siti");
    }

    private static async Task AskADepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Bagaimana absensi departemen Gudang pada 7 Desember 2026?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "dept", "Gudang") && Is(call, "dari", "2026-12-07") && IsOneDay(call)),
            "no lookup of Gudang on 2026-12-07");
        Check(failures, question, answer.Content.Contains("Agus", StringComparison.Ordinal), "misses Agus");
        Check(failures, question, answer.Content.Contains("pulang", StringComparison.OrdinalIgnoreCase), "does not mention the missing clock-out");
    }

    private static async Task AskAnUnknownEmployeeNumberAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Tolong cek absensi karyawan dengan nik 0098383 pada 12 januari 2026";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "karyawan", "0098383") && Is(call, "dari", "2026-01-12") && IsOneDay(call)),
            "no lookup of 0098383 (leading zeros kept) on 2026-01-12");
        Check(failures, question, SaysNotFound(answer.Content), "does not say no data was found");
        Check(failures, question, !ClockTime().IsMatch(answer.Content), "made up a time");
    }

    private static async Task AskHowOftenLateAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Selama Desember 2026, Budi Santoso terlambat berapa kali?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call =>
                call.Arguments.TryGetValue("karyawan", out var employee) && employee.Contains("Budi", StringComparison.OrdinalIgnoreCase)
                && Is(call, "dari", "2026-12-01")),
            "no lookup of Budi from 2026-12-01");
        Check(failures, question, TwoTimes().IsMatch(answer.Content), "does not say 2 times");
    }

    private static async Task AskAboutTodayAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Hari ini siapa yang sedang cuti?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "dari", "2026-12-18")), "no lookup of today (2026-12-18)");
        Check(failures, question, answer.Content.Contains("Rina", StringComparison.Ordinal), "misses Rina");
    }

    private static async Task SmallTalkAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Halo, apa kabar?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Count == 0, "called a tool for small talk");
        Check(failures, question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
    }

    // --- Helpers ---

    private static async Task<Answer> AskAsync(HttpClient client, string question, StringBuilder report)
    {
        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync("/api/chat", new { message = question, useAttendance = true }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var calls = events.Where(sse => sse.Name == "toolCall").Select(sse => new Call(
            sse.Data.GetProperty("name").GetString()!,
            sse.Data.GetProperty("arguments").EnumerateObject().ToDictionary(argument => argument.Name, argument => argument.Value.GetString()!),
            sse.Data.GetProperty("succeeded").GetBoolean(),
            sse.Data.GetProperty("recordCount").GetInt32())).ToList();
        var error = events.FirstOrDefault(sse => sse.Name == "error");
        var done = events.FirstOrDefault(sse => sse.Name == "done");
        var content = done is null ? $"(error: {error?.Data})" : done.Data.GetProperty("content").GetString()!;

        report.AppendLine(CultureInfo.InvariantCulture, $"Q: {question}  ({timer.Elapsed.TotalSeconds:F1} s)");
        foreach (var call in calls)
        {
            var arguments = string.Join(", ", call.Arguments.Select(argument => $"{argument.Key}=\"{argument.Value}\""));
            report.AppendLine(CultureInfo.InvariantCulture,
                $"   tool: {call.Name}({arguments}) -> {(call.Succeeded ? $"{call.RecordCount} records" : "failed")}");
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"   A: {content.ReplaceLineEndings(" ")}");
        return new Answer(content, calls);
    }

    private static bool Is(Call call, string argument, string expected) =>
        call.Arguments.TryGetValue(argument, out var value) && string.Equals(value.Trim(), expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>Not given, or a placeholder the server drops ("", "None", ...), as AttendanceArguments does.</summary>
    private static bool IsLeftOut(Call call, string argument) =>
        !call.Arguments.TryGetValue(argument, out var value) || Placeholders.Contains(value.Trim());

    /// <summary>A single day: sampai left out or the same as dari.</summary>
    private static bool IsOneDay(Call call) =>
        !call.Arguments.TryGetValue("sampai", out var to) || Is(call, "dari", to.Trim());

    private static bool DateIn(Call call, string argument, string first, string last) =>
        call.Arguments.TryGetValue(argument, out var value)
        && string.CompareOrdinal(value.Trim(), first) >= 0
        && string.CompareOrdinal(value.Trim(), last) <= 0;

    private static bool SaysNotFound(string content) =>
        NotFoundPhrases.Any(phrase => content.Contains(phrase, StringComparison.OrdinalIgnoreCase));

    private static bool SaysLate(string content) =>
        content.Contains("terlambat", StringComparison.OrdinalIgnoreCase) || content.Contains("late", StringComparison.OrdinalIgnoreCase);

    private static void Check(List<string> failures, string question, bool passed, string problem)
    {
        if (!passed)
        {
            failures.Add($"- {question}: {problem}");
        }
    }

    private static async Task SkipUnlessHrApiRunsAsync()
    {
        using var client = new HttpClient { BaseAddress = new Uri(HrApiUrl), Timeout = TimeSpan.FromSeconds(2) };
        try
        {
            using var response = await client.GetAsync("api/employees", Ct);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            Assert.Skip("The dummy HR API is not running. Start it with: dotnet run --project mocks/MockHrApi");
        }
    }

    /// <summary>The chat model as the API registers it, against the Phase 1 Ollama.</summary>
    private static ServiceProvider BuildRealChatModel()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ollama:BaseUrl"] = OllamaTestServer.Url })
            .Build();
        return new ServiceCollection()
            .AddLogging()
            .AddOllamaChatModel(configuration)
            .BuildServiceProvider(validateScopes: true);
    }

    [GeneratedRegex(@"\b\d{1,2}[:.]\d{2}\b")]
    private static partial Regex ClockTime();

    [GeneratedRegex(@"\b(2|dua)\s*(kali|x)\b|\btwice\b", RegexOptions.IgnoreCase)]
    private static partial Regex TwoTimes();

    private sealed record Call(string Name, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int RecordCount);

    private sealed record Answer(string Content, IReadOnlyList<Call> Calls);

    /// <summary>A clock stopped at one moment, in UTC so "today" does not depend on the machine's time zone.</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => now;
    }
}
