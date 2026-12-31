extern alias MaintenanceSim;

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.Chat.Application;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.QualityTests.Attendance;
using PrivateAI.QualityTests.Knowledge;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Chat;

/// <summary>
/// Whether a new question stays free of the earlier one, and a follow-up keeps it: the thirty conversations of
/// <see cref="ContextConversations"/> end to end, with the real model, the picker, and both simulators in memory. Judged by what
/// was asked of the sources and by the choices offered, not by how the answer is worded.
/// The criteria were set before measuring (design R2e, section 9), for every round: all new questions, other topics and ambiguous
/// ones right, and at least nine of the ten follow-ups.
/// Explicit because it loads the 8B model; three rounds take about half an hour. Run it with:
/// dotnet build backend/tests/PrivateAI.QualityTests
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Chat.ConversationContextQualityTests" -explicit only -showLiveOutput
/// PRIVATEAI_TEST_QUESTIONS=C12,C20 asks only those, PRIVATEAI_TEST_ROUNDS=1 asks once.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ConversationContextQualityTests(PostgresFixture postgres)
{
    private const int StandardRounds = 3;

    /// <summary>The follow-ups are completed by the model, so one of the ten may go wrong; the rest is decided by code.</summary>
    private const int FollowUpsThatMayFail = 1;

    private static readonly TimeSpan LongestAnswer = TimeSpan.FromMinutes(2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task A_new_question_starts_empty_and_a_follow_up_keeps_what_was_asked()
    {
        postgres.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        var asked = ContextConversations.All.Where(conversation => QualityTestModel.Asks($"C{conversation.Number}")).ToList();
        Assert.NotEmpty(asked);
        var report = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"Model: {QualityTestModel.Name} ({QualityTestModel.Thinking}), answer source chosen by the picker");

        await using var hr = new HrSystem().WithMaintenance();
        await using var maintenance = new MaintenanceSystem();
        using var models = RagAnswerQualityTests.BuildRealModels();
        var model = new CountingModel(new RewriteRecorder(models.GetRequiredService<IChatModel>(), report));
        await using var api = new ApiTestHost(
            postgres.ConnectionString,
            model,
            new Dictionary<string, string?>(hr.Settings(QualityTestModel.Settings())) { ["Connectors:maintenance:Token"] = MaintenanceSystem.Token },
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new AttendanceAnswerQualityTests.FixedClock(ContextConversations.Today));
                hr.Connect(services);
                services.AddHttpClient(McpToolServerFactory.HttpClientName).ConfigurePrimaryHttpMessageHandler(maintenance.Server.CreateHandler);
            });
        using var client = api.CreateClient();
        client.Timeout = LongestAnswer;

        var results = new List<Result>();
        var scores = new QualityScores("conversations");
        await scores.ReadSetupAsync(api.Services);
        for (var round = 1; round <= QualityTestModel.Rounds(StandardRounds); round++)
        {
            scores.StartRound();
            foreach (var conversation in asked)
            {
                var result = await HoldAsync(client, model, conversation, round, report);
                results.Add(result);
                scores.Add($"C{conversation}", result.Failures, answer: null);
            }
        }

        var tooMany = Summarize(results, report);
        await scores.ReportAsync(report);
        Assert.Empty(tooMany);
    }

    /// <summary>The totals per group and round, every failed check, and how long each kind of message took.</summary>
    /// <returns>The groups and rounds that miss their criterion.</returns>
    private static List<string> Summarize(List<Result> results, StringBuilder report)
    {
        var missed = new List<string>();
        foreach (var group in results.GroupBy(result => result.Conversation.Group))
        {
            var allowed = group.Key == ContextGroup.FollowUp ? FollowUpsThatMayFail : 0;
            var rounds = group.GroupBy(result => result.Round).ToList();
            report.AppendLine(CultureInfo.InvariantCulture,
                $"=== {group.Key}: {string.Join(", ", rounds.Select(round => $"{round.Count(result => result.Failures.Count == 0)}/{round.Count()}"))} (at most {allowed} wrong per round)");
            missed.AddRange(rounds.Where(round => round.Count(result => result.Failures.Count > 0) > allowed).Select(round => $"{group.Key}, round {round.Key}"));
        }

        report.AppendLine("=== Conversations with a failed check:");
        foreach (var conversation in results.Where(result => result.Failures.Count > 0).GroupBy(result => result.Conversation.Number).OrderBy(group => group.Key))
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"- C{conversation.First().Conversation}  (wrong in {conversation.Count()} rounds)");
            foreach (var failure in conversation.SelectMany(result => result.Failures).GroupBy(failure => failure))
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"    {failure.Count()}x {failure.Key}");
            }
        }

        report.AppendLine("=== Model calls and seconds per message, on average:");
        foreach (var step in results.SelectMany(result => result.Costs).GroupBy(cost => cost.Step).OrderBy(group => group.Key))
        {
            report.AppendLine(CultureInfo.InvariantCulture,
                $"- {step.Key}: {step.Average(cost => cost.ModelCalls):F1} calls, {step.Average(cost => cost.Seconds):F1} s ({step.Count()} messages)");
        }

        return missed;
    }

    private static async Task<Result> HoldAsync(
        HttpClient client, CountingModel model, ContextConversation conversation, int round, StringBuilder report)
    {
        report.AppendLine(CultureInfo.InvariantCulture, $"--- C{conversation.Number} round {round}");
        var failures = new List<string>();
        var costs = new List<Cost>();
        Guid? id = null;
        foreach (var message in conversation.Messages)
        {
            var before = model.Calls;
            var timer = Stopwatch.StartNew();
            Answer answer;
            try
            {
                answer = await SendAsync(client, message.Text, id, timer, report);
            }
            catch (TaskCanceledException exception) when (exception.InnerException is TimeoutException)
            {
                failures.Add($"\"{message.Text}\": no answer within {LongestAnswer.TotalSeconds:F0} seconds");
                report.AppendLine(CultureInfo.InvariantCulture, $"Q: {message.Text}  (no answer)");
                break;
            }

            id = answer.ConversationId;
            costs.Add(new Cost(message.Step, model.Calls - before, timer.Elapsed.TotalSeconds));
            failures.AddRange(Problems(message, answer).Select(problem => $"\"{message.Text}\": {problem}"));
        }

        return new Result(conversation, round, failures, costs);
    }

    // --- What a message must lead to ---

    private static IEnumerable<string> Problems(ContextMessage message, Answer answer)
    {
        var looked = answer.Calls.Where(call => call.ReadsData).ToList();
        if (message.Choices is { } choices)
        {
            return answer.Choices.Count == 0 ? [$"answered without asking: {Written(looked)}"] : ChoiceProblems(choices, answer.Choices);
        }

        if (message.NoData)
        {
            return looked.Count == 0 ? [] : [$"read data: {Written(looked)}"];
        }

        if (message.Lookup is not { } lookup)
        {
            return [];
        }

        if (answer.Choices.Count > 0)
        {
            return ["asked back instead of answering"];
        }

        if (answer.Source != lookup.Source)
        {
            return [$"answered from {answer.Source ?? "(no source)"} instead of {lookup.Source}"];
        }

        // More than one lookup is fine as long as one of them is what was asked.
        var judged = looked.Select(call => LookupProblems(lookup, call).ToList()).OrderBy(problems => problems.Count).FirstOrDefault();
        return judged ?? ["looked nothing up"];
    }

    private static IEnumerable<string> LookupProblems(ContextLookup lookup, Call call)
    {
        if (lookup.Tool is { } tool && !tool.Split('|').Contains(call.Name))
        {
            yield return $"asked {call.Name} instead of {tool}";
        }

        foreach (var must in lookup.Must.Where(must => !must.Split('|').Select(Condition.Read).Any(condition => condition.Holds(call.Arguments))))
        {
            yield return $"lost {must} ({Written([call])})";
        }

        foreach (var (name, value) in call.Arguments)
        {
            if (!ContextConversations.Presentation.Contains(name) && NamesSomething(name, value) && !lookup.Must.Any(must => Explains(must, name, call.Arguments)))
            {
                yield return $"carried {name}={value}";
            }
        }

        // Without rows there is nothing to draw, so what was asked for counts: the attendance data starts in December.
        var chart = call.Chart ?? (call.Records == 0 ? call.Arguments.GetValueOrDefault("jenis") ?? call.Arguments.GetValueOrDefault("chart") : null);
        if (lookup.Chart is { } kind && (chart is null || (kind != "any" && chart != kind)))
        {
            yield return $"drew {chart ?? "no chart"} instead of {kind}";
        }
    }

    /// <summary>Whether an argument is there for this condition. Of "dept~Gudang|kota~Gudang" only the one that holds is.</summary>
    private static bool Explains(string must, string argument, IReadOnlyDictionary<string, string> arguments)
    {
        var either = must.Split('|').Select(Condition.Read).ToList();
        return either.Any(condition => condition.Argument == argument && (either.Count == 1 || condition.Holds(arguments)));
    }

    /// <summary>
    /// "semua departemen" narrows nothing, "per kota" is how to count, and "status" is no status: all are left out before the
    /// data is asked. Only a yes-or-no argument means yes with its own name.
    /// </summary>
    private static bool NamesSomething(string name, string value) =>
        value.Trim() is { Length: > 0 } text
        && (name == "terlambat" || !text.Equals(name, StringComparison.OrdinalIgnoreCase))
        && !text.StartsWith("per ", StringComparison.OrdinalIgnoreCase)
        && !text.StartsWith("semua", StringComparison.OrdinalIgnoreCase)
        && !text.StartsWith("all", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> ChoiceProblems(ContextChoices expected, IReadOnlyList<string> offered)
    {
        if (offered.Count != 2)
        {
            yield return $"offered {offered.Count} choices: {string.Join(" | ", offered)}";
            yield break;
        }

        foreach (var word in expected.Both.Where(word => !offered.All(choice => Says(choice, word))))
        {
            yield return $"a choice misses \"{word}\": {string.Join(" | ", offered)}";
        }

        foreach (var word in expected.OnlyFirst.Where(word => !Says(offered[0], word) || Says(offered[1], word)))
        {
            yield return $"\"{word}\" must be in the first choice only: {string.Join(" | ", offered)}";
        }
    }

    private static bool Says(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    private static string Written(IEnumerable<Call> calls) => string.Join("; ", calls.Select(call =>
        $"{call.Name}({string.Join(", ", call.Arguments.Select(argument => $"{argument.Key}={argument.Value}"))})"));

    // --- Asking ---

    private static async Task<Answer> SendAsync(HttpClient client, string message, Guid? conversationId, Stopwatch timer, StringBuilder report)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { conversationId, message, source = SourceId.Auto }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var source = events.FirstOrDefault(sse => sse.Name == "source")?.Data;
        var calls = events.Where(sse => sse.Name == "toolCall").Select(sse => ReadCall(sse.Data)).ToList();
        var done = events.FirstOrDefault(sse => sse.Name == "done")?.Data;
        var content = done?.GetProperty("content").GetString() ?? $"(error: {events.FirstOrDefault(sse => sse.Name == "error")?.Data})";
        List<string> choices = done?.TryGetProperty("choices", out var offered) == true && offered.ValueKind == JsonValueKind.Array
            ? [.. offered.EnumerateArray().Select(choice => choice.GetProperty("question").GetString()!)]
            : [];

        report.AppendLine(CultureInfo.InvariantCulture, $"Q: {message}  ({timer.Elapsed.TotalSeconds:F1} s)")
            .AppendLine(CultureInfo.InvariantCulture, $"   source: {source?.GetProperty("source").GetString() ?? "(none)"} ({source?.GetProperty("chosenBy").GetString()})");
        foreach (var call in calls)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"   tool: {Written([call])} -> {(call.Succeeded ? $"{call.Records} records" : "failed")}, chart {call.Chart ?? "none"}");
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"   A: {content.ReplaceLineEndings(" ")}");
        return new Answer(
            events.First(sse => sse.Name == "conversation").Data.GetProperty("conversationId").GetGuid(),
            source?.GetProperty("source").GetString(),
            calls,
            choices);
    }

    private static Call ReadCall(JsonElement call) => new(
        call.GetProperty("name").GetString()!,
        call.GetProperty("arguments").EnumerateObject().ToDictionary(argument => argument.Name, argument => argument.Value.GetString()!),
        call.GetProperty("succeeded").GetBoolean(),
        call.GetProperty("recordCount").GetInt32(),
        call.GetProperty("chart") is { ValueKind: JsonValueKind.Object } chart ? chart.GetProperty("kind").GetString() : null);

    /// <summary>"per=status", "dept~Produksi" or "dari=2026-12-01..2026-12-05".</summary>
    private sealed record Condition(string Argument, char Operator, string Value)
    {
        public static Condition Read(string text)
        {
            var at = text.IndexOfAny(['=', '~']);
            return new Condition(text[..at], text[at], text[(at + 1)..]);
        }

        public bool Holds(IReadOnlyDictionary<string, string> arguments)
        {
            if (!arguments.TryGetValue(Argument, out var given))
            {
                return false;
            }

            given = given.Trim();
            return Operator == '~' ? given.Contains(Value, StringComparison.OrdinalIgnoreCase)
                : Value.Split("..") is [var first, var last] ? string.CompareOrdinal(given, first) >= 0 && string.CompareOrdinal(given, last) <= 0
                : string.Equals(given, Value, StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed record Call(string Name, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int Records, string? Chart)
    {
        /// <summary>A call that failed gave no data, and the help tools only say what can be asked.</summary>
        public bool ReadsData => Succeeded && !Name.StartsWith("bantuan_", StringComparison.Ordinal);
    }

    private sealed record Answer(Guid ConversationId, string? Source, IReadOnlyList<Call> Calls, IReadOnlyList<string> Choices);

    private sealed record Cost(ContextStep Step, int ModelCalls, double Seconds);

    private sealed record Result(ContextConversation Conversation, int Round, IReadOnlyList<string> Failures, IReadOnlyList<Cost> Costs);

    /// <summary>Counts the requests to the real model.</summary>
    private sealed class CountingModel(IChatModel model) : IChatModel
    {
        private int _calls;

        public int Calls => _calls;

        public IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return model.StreamReplyAsync(request, cancellationToken);
        }
    }

    /// <summary>The maintenance simulator in memory, with a token only this test knows.</summary>
    private sealed class MaintenanceSystem : WebApplicationFactory<MaintenanceSim::Program>
    {
        public static readonly string Token = $"quality-{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("Maintenance:ApiToken", Token);
    }
}
