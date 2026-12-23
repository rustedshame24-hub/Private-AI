using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.AI;
using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Employees;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;
using PrivateAI.IntegrationTests.Api;
using PrivateAI.IntegrationTests.Knowledge;
using PrivateAI.IntegrationTests.Ollama;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.RAG.Qdrant;
using static PrivateAI.IntegrationTests.Api.KnowledgeApiCalls;
using static PrivateAI.IntegrationTests.Chat.AnswerSourcePickerDataset;

namespace PrivateAI.IntegrationTests.Chat;

/// <summary>
/// Measures how well the chat model picks the answer source of a message with <see cref="AnswerSourcePicker"/>
/// (docs/plans/2026-12-23-answer-source-picker-design.md, sections 4 and 7), and, for comparison, approach B: every
/// tool in one menu. Run it before and after changing the picker's instructions, or for another model.
/// Explicit because it needs Ollama, Docker (PostgreSQL and Qdrant for the document search) and loads the models
/// (±6 minutes: the handbook is indexed, then every question is asked without and with the closest passage). Run it with:
/// .cache/artifacts/bin/PrivateAI.IntegrationTests/debug/PrivateAI.IntegrationTests.exe -method "PrivateAI.IntegrationTests.Chat.AnswerSourcePickerQualityTests.The_picker_chooses_the_answer_source_of_each_question" -explicit only -showLiveOutput
/// and PRIVATEAI_TEST_CHAT_MODEL=qwen3:8b for another model.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class AnswerSourcePickerQualityTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>
{
    // The picker runs at temperature 0, so one round is the answer it always gives.
    private const int Rounds = 1;
    private const int ContextWindowTokens = 4096;
    private const string SearchToolName = "cari_dokumen";

    private static readonly Dictionary<string, AnswerSource> SourceOfLabel = new()
    {
        [ChatSource] = AnswerSource.Chat,
        [DocumentsSource] = AnswerSource.Documents,
        [AttendanceSource] = AnswerSource.Attendance,
        [EmployeesSource] = AnswerSource.Employees,
    };

    // Approach B is slow (every tool and both instructions in each request), so it runs on every third question.
    private const int ComparisonSampleEvery = 3;

    // The design's criteria (section 4.2), fixed before measuring.
    private const double MinimumShareRight = 0.95;
    private const double MaximumShareOfDataToChat = 0.05;
    private static readonly TimeSpan MaximumAverageTime = TimeSpan.FromSeconds(3);

    private static readonly DateOnly Today = new(2026, 12, 19);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// A1 without and A2 with the closest passage (step 4c, section 3.9 of the design). For A2 the handbook and
    /// <see cref="OtherDocuments"/> are indexed (bge-m3 on the CPU, Qdrant), and each question with ready documents is
    /// searched first, as the chat does. The criteria hold for A2, which is what the chat runs; A1 is the comparison.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task The_picker_chooses_the_answer_source_of_each_question()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        var report = Header("Cara A: AnswerSourcePicker");
        using var models = RagAnswerQualityTests.BuildRealModels();
        var picker = new AnswerSourcePicker(models.GetRequiredService<IChatModel>(), await PickerOptionsAsync());
        await using var api = new ApiTestHost(
            (await postgres.CreateIsolatedDatabaseAsync(Ct))!,
            models.GetRequiredService<IChatModel>(),
            new Dictionary<string, string?>(qdrant.Settings($"picker_{Guid.NewGuid():N}", new QdrantOptions().VectorSize)
                .Concat(QualityTestModel.Settings())),
            models.GetRequiredService<ITextEmbedder>());
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);
        await RagAnswerQualityTests.UploadHandbookAsync(client);
        foreach (var (fileName, text) in OtherDocuments)
        {
            await WaitForStatusAsync(client, await UploadReadyOrNotAsync(client, fileName, Encoding.UTF8.GetBytes(text)), "ready");
        }

        using var scope = api.Services.CreateScope();
        var search = scope.ServiceProvider.GetRequiredService<SearchKnowledgeHandler>();

        async Task<Pick> PickAsync(PickerCase one, bool withClosestPassage)
        {
            var previous = one.Previous is { } label ? SourceOfLabel[label] : (AnswerSource?)null;
            var watch = Stopwatch.StartNew();
            IReadOnlyList<KnowledgeSearchResult>? passages = null;
            if (withClosestPassage && one.DocumentsReady)
            {
                var outcome = await search.SearchAsync(new SearchKnowledgeQuery(one.Message, Limit: null), Ct);
                passages = Assert.IsType<KnowledgeSearchCompleted>(outcome).Results;
            }

            var pick = await picker.PickAsync(one.Message, previous, one.DocumentsReady, passages, QualityTestModel.Name, Ct);
            var chosen = SourceOfLabel.Single(source => source.Value == pick.Source).Key;
            var closest = passages is null ? null
                : passages.MaxBy(passage => passage.Score) is { } best
                    ? string.Create(CultureInfo.InvariantCulture, $"{best.FileName} {best.Score:0.00}")
                    : "tidak ada yang mirip";
            return new Pick(chosen, Valid: pick.ChosenBy == AnswerSourceChosenBy.Picker, watch.Elapsed, closest);
        }

        // Loads the models, so the first measured question is not slower than the rest.
        await PickAsync(Cases[0], withClosestPassage: true);

        // Plain text and leaving out the previous source were measured once and were worse (design doc, section 7).
        await MeasureAsync(report, "A1: JSON schema + sumber sebelumnya, suhu 0, tanpa potongan terdekat", Cases, one => PickAsync(one, false));
        var main = await MeasureAsync(report, "A2: seperti A1 + potongan dokumen terdekat (langkah 4c)", Cases, one => PickAsync(one, true));

        var failures = Criteria(main);
        report.AppendLine(CultureInfo.InvariantCulture, $"=== Kriteria A2: {failures.Count} tidak terpenuhi");
        failures.ForEach(failure => report.AppendLine(failure));
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.Empty(failures);
    }

    /// <summary>
    /// Approach B for comparison: the attendance tools, the employee tools and a document search tool in one menu,
    /// with both menus' instructions. Right when every tool called belongs to the right source, or none for "biasa".
    /// </summary>
    [Fact(Explicit = true)]
    public async Task Every_tool_in_one_menu_chooses_the_answer_source_for_comparison()
    {
        postgres.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        var report = Header("Cara B: semua alat dalam satu menu (pembanding)");
        using var models = BuildRealChatModel();
        var chatModel = models.GetRequiredService<IChatModel>();
        await using var api = new ApiTestHost(postgres.ConnectionString, chatModel, QualityTestModel.Settings());
        using var scope = api.Services.CreateScope();
        var attendance = scope.ServiceProvider.GetRequiredService<AttendanceToolbox>();
        var employees = scope.ServiceProvider.GetRequiredService<EmployeeToolbox>();
        var basePrompt = scope.ServiceProvider.GetRequiredService<ChatOptions>().SystemPrompt;

        var search = new ChatTool(SearchToolName, "Search the company's documents (rules, policies, SOPs, procedures) for the user's question.",
            [new ChatToolParameter("pertanyaan", "The user's question.", Required: true)]);
        var sourceOf = attendance.Tools.ToDictionary(tool => tool.Name, _ => AttendanceSource);
        employees.Tools.ToList().ForEach(tool => sourceOf[tool.Name] = EmployeesSource);
        sourceOf[search.Name] = DocumentsSource;

        var prompt = $"{basePrompt}\n\n{attendance.Instructions(Today)}\n\n{employees.Instructions(Today)}\n\n" +
                     $"- For the company's rules, policies, SOPs and procedures, call {SearchToolName} with the question.\n" +
                     "- For greetings, thanks, writing help and general knowledge, reply without calling a tool.";
        var tools = attendance.Tools.Concat(employees.Tools).Append(search).ToList();
        var definitionCharacters = JsonSerializer.Serialize(tools).Length;
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Perkiraan token instruksi + definisi alat: {(prompt.Length + definitionCharacters) / 3} dari context window {ContextWindowTokens}");

        async Task<Pick> AskAsync(PickerCase one)
        {
            var offered = one.DocumentsReady ? tools : [.. tools.Where(tool => tool.Name != SearchToolName)];
            var previous = one.Previous is null ? string.Empty : $"\n- The previous question was answered from: {one.Previous}.";
            var request = new ChatRequest(QualityTestModel.Name,
                [new ChatTurn(ChatRole.System, prompt + previous), new ChatTurn(ChatRole.User, one.Message)],
                ContextWindowTokens, offered, Think, Temperature);
            var watch = Stopwatch.StartNew();
            var called = new HashSet<string>();
            await foreach (var update in chatModel.StreamReplyAsync(request, Ct))
            {
                if (update is ChatToolCallRequested toolCall)
                {
                    called.Add(sourceOf.GetValueOrDefault(toolCall.ToolCall.Name, $"alat asing {toolCall.ToolCall.Name}"));
                }
            }

            var chosen = called.Count switch
            {
                0 => ChatSource,
                1 => called.Single(),
                _ => $"campur ({string.Join(", ", called.Order(StringComparer.Ordinal))})",
            };
            return new Pick(chosen, Valid: true, watch.Elapsed);
        }

        await AskAsync(Cases[0]);
        var sample = Cases.Where((_, index) => index % ComparisonSampleEvery == 0).ToList();
        await MeasureAsync(report, $"B: semua alat + kedua instruksi, {sample.Count} pertanyaan (tiap ke-{ComparisonSampleEvery})", sample, AskAsync);
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
    }

    // --- Approach A: the picker ---

    /// <summary>
    /// The chat settings the picker reads: the context window, and thinking off for a model that can think (qwen3),
    /// as ModelsWithThinkingOff does in appsettings.
    /// </summary>
    private static async Task<ChatOptions> PickerOptionsAsync()
    {
        var model = QualityTestModel.Name;
        return new ChatOptions
        {
            DefaultModel = model,
            AllowedModels = [model],
            ModelsWithThinkingOff = await CanThinkAsync() ? [model] : [],
            ContextWindowTokens = ContextWindowTokens,
            SystemPrompt = "-",
        };
    }

    private static async Task<bool> CanThinkAsync()
    {
        using var client = new HttpClient { BaseAddress = new Uri(OllamaTestServer.Url) };
        using var response = await client.PostAsJsonAsync("api/show", new { model = QualityTestModel.Name }, Ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return json.RootElement.TryGetProperty("capabilities", out var capabilities)
               && capabilities.EnumerateArray().Any(capability => capability.GetString() == "thinking");
    }

    // --- Measuring and reporting ---

    private static async Task<List<Outcome>> MeasureAsync(
        StringBuilder report, string title, IReadOnlyList<PickerCase> cases, Func<PickerCase, Task<Pick>> pick)
    {
        var outcomes = new List<Outcome>();
        for (var round = 1; round <= Rounds; round++)
        {
            foreach (var one in cases)
            {
                outcomes.Add(new Outcome(one, await pick(one)));
            }
        }

        var right = outcomes.Count(outcome => outcome.IsRight);
        var times = outcomes.Select(outcome => outcome.Pick.Elapsed.TotalMilliseconds).ToList();
        report.AppendLine()
            .AppendLine(CultureInfo.InvariantCulture,
                $"=== {title}: {right}/{outcomes.Count} benar ({Percent(right, outcomes.Count)}), tidak valid {outcomes.Count(outcome => !outcome.Pick.Valid)}, " +
                $"rata-rata {times.Average():0} ms, terlama {times.Max():0} ms ({Rounds} ronde)");

        foreach (var group in outcomes.GroupBy(outcome => outcome.Case.Group))
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"  {group.Key}: {group.Count(outcome => outcome.IsRight)}/{group.Count()}");
        }

        report.AppendLine("  Sumber benar -> dipilih:");
        foreach (var expected in outcomes.GroupBy(outcome => outcome.Case.Expected))
        {
            var chosen = expected.GroupBy(outcome => outcome.Pick.Chosen).OrderByDescending(group => group.Count())
                .Select(group => $"{group.Key} {group.Count()}");
            report.AppendLine(CultureInfo.InvariantCulture, $"    {expected.Key}: {string.Join(", ", chosen)}");
        }

        report.AppendLine("  Salah:");
        foreach (var wrong in outcomes.Where(outcome => !outcome.IsRight).GroupBy(outcome => outcome.Case))
        {
            var previous = wrong.Key.Previous is { } source ? $", sebelumnya {source}" : string.Empty;
            var documents = wrong.Key.DocumentsReady ? string.Empty : ", tanpa dokumen";
            var closest = wrong.First().Pick.Closest is { } passage ? $", terdekat: {passage}" : string.Empty;
            report.AppendLine(CultureInfo.InvariantCulture,
                $"    - [{wrong.Key.Group}] \"{wrong.Key.Message}\"{previous}{documents}{closest} -> {string.Join(", ", wrong.Select(outcome => outcome.Pick.Chosen))} (benar: {wrong.Key.Expected})");
        }

        return outcomes;
    }

    private static List<string> Criteria(List<Outcome> outcomes)
    {
        var failures = new List<string>();
        var right = outcomes.Count(outcome => outcome.IsRight);
        if (right < MinimumShareRight * outcomes.Count)
        {
            failures.Add($"- Benar {Percent(right, outcomes.Count)}, kurang dari {MinimumShareRight:P0}");
        }

        var greetingsToData = outcomes.Count(outcome => outcome.Case.Group == "salam" && outcome.Pick.Chosen != ChatSource);
        if (greetingsToData > 0)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"- {greetingsToData} salam atau terima kasih dikirim ke sumber data"));
        }

        var chatToData = outcomes.Count(outcome => outcome.Case.Group != "salam" && outcome.Case.Expected == ChatSource && outcome.Pick.Chosen != ChatSource);
        if (chatToData > Rounds)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"- {chatToData} pertanyaan biasa dikirim ke sumber data (paling banyak 1 per ronde)"));
        }

        var data = outcomes.Where(outcome => outcome.Case.Expected != ChatSource).ToList();
        var dataToChat = data.Count(outcome => outcome.Pick.Chosen == ChatSource && !outcome.IsRight);
        if (dataToChat > MaximumShareOfDataToChat * data.Count)
        {
            failures.Add($"- {Percent(dataToChat, data.Count)} pertanyaan data jatuh ke biasa (paling banyak {MaximumShareOfDataToChat:P0})");
        }

        var invalid = outcomes.Count(outcome => !outcome.Pick.Valid);
        if (invalid > 0)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"- {invalid} jawaban pemilih tidak valid"));
        }

        var average = TimeSpan.FromMilliseconds(outcomes.Average(outcome => outcome.Pick.Elapsed.TotalMilliseconds));
        if (average > MaximumAverageTime)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"- Rata-rata {average.TotalSeconds:0.0} detik, lebih dari {MaximumAverageTime.TotalSeconds:0} detik"));
        }

        return failures;
    }

    private static StringBuilder Header(string title) =>
        new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"{title}. Model: {QualityTestModel.Name} ({QualityTestModel.Setup})")
            .AppendLine(CultureInfo.InvariantCulture, $"{Cases.Count} pertanyaan, {Rounds} ronde");

    private static string Percent(int part, int whole) =>
        (whole == 0 ? 0 : (double)part / whole).ToString("P0", CultureInfo.InvariantCulture);

    private static bool? Think => QualityTestModel.Thinking switch
    {
        "thinking off" => false,
        "thinking on" => true,
        _ => null,
    };

    private static double? Temperature =>
        QualityTestModel.Settings().TryGetValue("Chat:Temperature", out var text) && text is not null
            ? double.Parse(text, CultureInfo.InvariantCulture)
            : null;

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

    /// <param name="Closest">The closest passage the picker was told about, for the report; <c>null</c> when none was searched.</param>
    private sealed record Pick(string Chosen, bool Valid, TimeSpan Elapsed, string? Closest = null);

    private sealed record Outcome(PickerCase Case, Pick Pick)
    {
        public bool IsRight => Case.IsRight(Pick.Chosen);
    }
}
