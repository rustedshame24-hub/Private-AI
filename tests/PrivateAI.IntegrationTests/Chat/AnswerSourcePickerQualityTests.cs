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
using PrivateAI.IntegrationTests.Api;
using PrivateAI.IntegrationTests.Ollama;
using PrivateAI.IntegrationTests.Persistence;
using static PrivateAI.IntegrationTests.Chat.AnswerSourcePickerDataset;

namespace PrivateAI.IntegrationTests.Chat;

/// <summary>
/// Measures, before anything is built, how well the chat model picks the answer source of a message
/// (docs/plans/2026-12-23-answer-source-picker-design.md, section 4): approach A, one round that only names the
/// source, in three variants, and approach B, every tool in one menu, for comparison. Nothing here is product code:
/// the picker's instructions are a draft, sent straight to Ollama.
/// Explicit because it needs Ollama and loads the model. Run it with:
/// tests/PrivateAI.IntegrationTests/bin/Debug/net10.0/PrivateAI.IntegrationTests.exe -class "PrivateAI.IntegrationTests.Chat.AnswerSourcePickerQualityTests" -explicit only -showLiveOutput
/// and PRIVATEAI_TEST_CHAT_MODEL=qwen3:8b for another model.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class AnswerSourcePickerQualityTests(PostgresFixture postgres)
{
    // The picker runs at temperature 0, so one round is the answer it always gives.
    private const int Rounds = 1;
    private const double PickerTemperature = 0;
    private const int ContextWindowTokens = 4096;
    private const string SourceProperty = "sumber";
    private const string SearchToolName = "cari_dokumen";

    // Approach B is slow (every tool and both instructions in each request), so it runs on every third question.
    private const int ComparisonSampleEvery = 3;

    // The design's criteria (section 4.2), fixed before measuring.
    private const double MinimumShareRight = 0.95;
    private const double MaximumShareOfDataToChat = 0.05;
    private static readonly TimeSpan MaximumAverageTime = TimeSpan.FromSeconds(3);

    private static readonly DateOnly Today = new(2026, 12, 19);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task The_picker_chooses_the_answer_source_of_each_question()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        var report = Header("Cara A: satu ronde yang hanya memilih sumber");
        using var client = new HttpClient { BaseAddress = new Uri(OllamaTestServer.Url), Timeout = TimeSpan.FromMinutes(5) };

        var canThink = await CanThinkAsync(client);

        // Loads the model, so the first measured question is not slower than the rest.
        await PickAsync(client, Cases[0], canThink);

        // Plain text and leaving out the previous source were measured once and were worse (design doc, section 7).
        var main = await MeasureAsync(report, "A1: JSON schema + sumber sebelumnya, suhu 0", Cases, one => PickAsync(client, one, canThink));

        var failures = Criteria(main);
        report.AppendLine(CultureInfo.InvariantCulture, $"=== Kriteria A1: {failures.Count} tidak terpenuhi");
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

    // --- Approach A: the picker round ---

    private static async Task<bool> CanThinkAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("api/show", new { model = QualityTestModel.Name }, Ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return json.RootElement.TryGetProperty("capabilities", out var capabilities)
               && capabilities.EnumerateArray().Any(capability => capability.GetString() == "thinking");
    }

    private static async Task<Pick> PickAsync(HttpClient client, PickerCase one, bool canThink)
    {
        var offered = Offered(one);
        var body = new Dictionary<string, object>
        {
            ["model"] = QualityTestModel.Name,
            ["stream"] = false,
            ["messages"] = new[]
            {
                new { role = "system", content = PickerInstructions(offered, one.DocumentsReady) },
                new { role = "user", content = UserTurn(one) },
            },
            ["options"] = new Dictionary<string, object> { ["num_ctx"] = ContextWindowTokens, ["temperature"] = PickerTemperature },
            ["format"] = new
            {
                type = "object",
                properties = new Dictionary<string, object> { [SourceProperty] = new { type = "string", @enum = offered } },
                required = new[] { SourceProperty },
            },
        };

        // Thinking only slows a one-word choice down, so a model that can think (qwen3) is told not to.
        if (canThink)
        {
            body["think"] = false;
        }

        var watch = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync("api/chat", body, Ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var content = json.RootElement.GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
        var elapsed = watch.Elapsed;

        var chosen = FromJson(content, offered);
        return chosen is null
            ? new Pick(one.Previous ?? ChatSource, Valid: false, elapsed)
            : new Pick(chosen, Valid: true, elapsed);
    }

    private static string[] Offered(PickerCase one) =>
        one.DocumentsReady ? [AttendanceSource, EmployeesSource, DocumentsSource, ChatSource] : [AttendanceSource, EmployeesSource, ChatSource];

    private static string PickerInstructions(string[] offered, bool documentsReady)
    {
        var jsonExample = $"{{\"{SourceProperty}\": \"{AttendanceSource}\"}}";
        var documents = documentsReady
            ? """
              - dokumen: the company's documents: rules, policies, SOPs and procedures, such as leave entitlement, overtime rules, allowances (meals, transport, business trips), safety, machines and materials, and how to use the company's own systems and accounts.
              """
            : string.Empty;
        var documentRules = documentsReady
            ? """
              - Leave or absence of employees on dates is absensi; how many leave days the rules give is dokumen.
              - What this company gives, allows or requires, and how things are done here, is dokumen; the same question about the world in general is biasa.
              """
            : "- There are no company documents: questions about rules, policies or procedures are biasa.";
        var documentExamples = documentsReady
            ? """
              - "berapa hari izin menikah menurut peraturan perusahaan?" -> dokumen
              - "langkah aman sebelum membersihkan mesin press?" -> dokumen
              """
            : string.Empty;
        return $"""
            You choose where a company assistant gets the answer to the user's message. Reply with JSON only, such as {jsonExample}; "{SourceProperty}" is one of: {string.Join(", ", offered)}.
            - absensi: attendance in the HR system, day by day: who was present (hadir), sick (sakit), on leave (cuti), absent (tidak hadir, tidak masuk) or late (terlambat) on which dates, clock-in and clock-out times, and counts, percentages and charts of attendance.
            - karyawan: the employees in the HR system: name, employee number (NIK), department, education (pendidikan, lulusan), city, address, age, birthday, join date and years of service; and lists, summaries, counts, averages and charts of employees.
            {documents}
            - biasa: everything else: greetings and thanks, writing help (emails, announcements, greetings, translations, summarising a text the user gives), calculations, general knowledge, and what the assistant can do.
            Rules:
            {documentRules}
            - How many employees there are, by any property (department, city, education, age, years of service, or one the data may not have), is karyawan; how many were present, absent or late is absensi.
            - Writing a text (an email, an announcement, a greeting card) is biasa, even about employees. A summary, list, count or chart of employees or attendance is not writing: it is karyawan or absensi.
            - "masuk" with a year, or "terakhir masuk" and "pertama masuk", is the day an employee joined: karyawan. "masuk" on a day or date is attendance: absensi.
            - A short message that continues the previous question ("bikin grafiknya", "kalau bulan lalu?", "yang SMA saja") keeps the previous answer source. A message that clearly asks about something else takes its own source. Thanks and greetings are always biasa.
            Examples:
            - "siapa yang izin sakit hari Senin?" -> absensi
            - "grafik keterlambatan per departemen bulan lalu" -> absensi
            - "berapa orang lulusan SMK di bagian QC?" -> karyawan
            - "daftar karyawan yang tinggal di Bandung" -> karyawan
            - "siapa yang berulang tahun bulan ini?" -> karyawan
            - "rekap karyawan per kota dalam bentuk grafik" -> karyawan
            {documentExamples}
            - "tolong buatkan ucapan selamat ulang tahun untuk rekan kerja" -> biasa
            - previous answer source karyawan, "yang di QC saja" -> karyawan
            - previous answer source absensi, "oke makasih" -> biasa
            """;
    }

    private static string UserTurn(PickerCase one) =>
        one.Previous is { } previous
            ? $"Previous answer source: {previous}\nMessage: {one.Message}"
            : $"Previous answer source: none (first message)\nMessage: {one.Message}";

    private static string? FromJson(string content, string[] offered)
    {
        try
        {
            using var json = JsonDocument.Parse(content);
            return json.RootElement.TryGetProperty(SourceProperty, out var source) && source.GetString() is { } named && offered.Contains(named)
                ? named
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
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
            report.AppendLine(CultureInfo.InvariantCulture,
                $"    - [{wrong.Key.Group}] \"{wrong.Key.Message}\"{previous}{documents} -> {string.Join(", ", wrong.Select(outcome => outcome.Pick.Chosen))} (benar: {wrong.Key.Expected})");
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

    private sealed record Pick(string Chosen, bool Valid, TimeSpan Elapsed);

    private sealed record Outcome(PickerCase Case, Pick Pick)
    {
        public bool IsRight => Case.IsRight(Pick.Chosen);
    }
}
