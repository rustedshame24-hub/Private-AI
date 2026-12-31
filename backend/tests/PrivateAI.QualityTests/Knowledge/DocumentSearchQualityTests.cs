using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.AI;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.RAG.Qdrant;
using PrivateAI.TestSupport;
using static PrivateAI.TestSupport.KnowledgeApiCalls;

namespace PrivateAI.QualityTests.Knowledge;

/// <summary>
/// How well the document search finds the right passage, through the API's search endpoint with the real index:
/// PostgreSQL and Qdrant (throwaway containers) and the embedding model on the CPU; no chat model, so a run gives the same
/// numbers every time. A question that comes after another one is asked in the chat, where the backend decides what is searched.
/// The questions are those of <see cref="DocumentSearchDataset"/>, asked three times: with a file per topic, and with the same
/// topics in a few long text files, as a real SOP book is, with and without blank lines between them. Questions about names have
/// documents of their own.
/// Explicit because it loads bge-m3 and embeds every document. Run it with:
/// dotnet build backend/tests/PrivateAI.QualityTests
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Knowledge.DocumentSearchQualityTests" -explicit only -showLiveOutput
/// Settings can be tried without changing the code: SEARCH_SETTINGS="Knowledge:Chunking:MaxChunkCharacters=400;Embedding:Model=qwen3-embedding:0.6b".
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class DocumentSearchQualityTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>
{
    private const string SearchPath = "/api/knowledge/search";
    private const string SettingsVariable = "SEARCH_SETTINGS";

    /// <summary>Topics in one long file: about 2,500 characters, more than one passage at any size.</summary>
    private const int TopicsPerLongFile = 12;

    /// <summary>Mixes the topics of a long file the same way every run.</summary>
    private const int ShuffleSeed = 3;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task The_search_finds_the_right_document_with_a_file_per_topic()
    {
        using var models = RagAnswerQualityTests.BuildRealModels(TriedSettings());
        await using var api = await StartAsync(models);
        using var client = Client(api);
        var older = await UploadReadyAsync(client, DocumentSearchDataset.OldShiftHandover.FileName, DocumentSearchDataset.OldShiftHandover.Text);
        foreach (var topic in DocumentSearchDataset.Topics)
        {
            await UploadReadyAsync(client, topic.FileName, topic.Text, topic == DocumentSearchDataset.ShiftHandover ? older : null);
        }

        await MeasureAsync("search", api, client, DocumentSearchDataset.Questions, (hit, question) => hit.FileName == question.Topic);
    }

    /// <summary>The search on words is for these. Those that are off topic are asked again, as every question shares some word.</summary>
    [Fact(Explicit = true)]
    public async Task The_search_finds_names_in_documents_made_from_one_template()
    {
        using var models = RagAnswerQualityTests.BuildRealModels(TriedSettings());
        await using var api = await StartAsync(models);
        using var client = Client(api);
        foreach (var topic in DocumentSearchDataset.Topics.Concat(DocumentSearchDataset.SupplierTopics))
        {
            await UploadReadyAsync(client, topic.FileName, topic.Text);
        }

        await MeasureAsync(
            "search-names",
            api,
            client,
            [.. DocumentSearchDataset.NameQuestions, .. DocumentSearchDataset.Questions.Where(question => question.Kind is SearchKind.OffTopic or SearchKind.Meaning)],
            (hit, question) => hit.FileName == question.Topic);
    }

    /// <summary>A Word or text file has a blank line between its topics; the text of a PDF page often has only line ends.</summary>
    [Theory(Explicit = true)]
    [InlineData("blank lines")]
    [InlineData("line ends")]
    public async Task The_search_finds_the_right_passage_in_long_files_about_many_topics(string between)
    {
        var separator = between == "blank lines" ? "\n\n" : "\n";
        using var models = RagAnswerQualityTests.BuildRealModels(TriedSettings());
        await using var api = await StartAsync(models);
        using var client = Client(api);
        var topics = DocumentSearchDataset.Topics.ToArray();
        new Random(ShuffleSeed).Shuffle(topics);
        foreach (var (index, file) in topics.Chunk(TopicsPerLongFile).Index())
        {
            await UploadReadyAsync(client, $"buku-sop-{index + 1}.txt", string.Join(separator, file.Select(topic => topic.Text)));
        }

        var names = topics.ToDictionary(topic => topic.FileName, topic => topic.Name);
        await MeasureAsync(
            $"search-long-files-{between.Replace(' ', '-')}",
            api,
            client,
            DocumentSearchDataset.Questions,
            // The passage must say what its facts are about, or the model cannot know which machine the pressure belongs to.
            (hit, question) => hit.Text.Contains(names[question.Topic!], StringComparison.Ordinal)
                && hit.Text.Contains(question.Fact!, StringComparison.Ordinal));
    }

    /// <summary>The API with a database and an index of its own, so that a test only finds the documents it uploads.</summary>
    private async Task<ApiTestHost> StartAsync(ServiceProvider models)
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        var database = await postgres.CreateIsolatedDatabaseAsync(Ct);
        Assert.NotNull(database);
        TestContext.Current.TestOutputHelper?.WriteLine($"Settings: {Environment.GetEnvironmentVariable(SettingsVariable) ?? "(as shipped)"}");
        var settings = qdrant.Settings($"search_{Guid.NewGuid():N}", new QdrantOptions().VectorSize);
        foreach (var (name, value) in TriedSettings())
        {
            settings[name] = value;
        }

        return new ApiTestHost(
            database, new DocumentsPicker(), settings, models.GetRequiredService<ITextEmbedder>());
    }

    private static Dictionary<string, string?> TriedSettings() =>
        (Environment.GetEnvironmentVariable(SettingsVariable) ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(setting => setting.Split('=', 2))
            .ToDictionary(parts => parts[0], string? (parts) => parts[1]);

    private static HttpClient Client(ApiTestHost api)
    {
        var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);
        return client;
    }

    private static async Task<Guid> UploadReadyAsync(HttpClient client, string fileName, string text, Guid? replaces = null)
    {
        var id = await UploadReadyOrNotAsync(client, fileName, Encoding.UTF8.GetBytes(text), replaces);
        await WaitForStatusAsync(client, id, "ready");
        return id;
    }

    /// <summary>Asks every question, writes what was found, and fails when a kind does not get all of its questions.</summary>
    /// <param name="test">Names the file with the scores.</param>
    private static async Task MeasureAsync(
        string test, ApiTestHost api, HttpClient client, IReadOnlyList<SearchQuestion> questions, Func<Hit, SearchQuestion, bool> answers)
    {
        var report = new StringBuilder();
        var scores = new QualityScores(test);
        await scores.ReadSetupAsync(api.Services);
        var counts = questions.GroupBy(question => question.Kind).ToDictionary(kind => kind.Key, kind => new Count(kind.Count()));
        foreach (var question in questions)
        {
            var hits = question.Earlier is { } earlier ? await ChatAsync(client, earlier, question.Text) : await SearchAsync(client, question.Text);
            var rank = question.Topic is null ? 0 : hits.FindIndex(hit => answers(hit, question)) + 1;
            var right = question.Kind switch
            {
                SearchKind.MissingCode or SearchKind.OffTopic => hits.Count == 0,
                SearchKind.Meaning => rank > 0, // among the passages the model reads
                SearchKind.Version => rank == 1 && hits.TrueForAll(hit => hit.FileName != DocumentSearchDataset.OldShiftHandover.FileName),
                _ => rank == 1,
            };
            counts[question.Kind].Add(right, rank);
            var line = $"{question.Kind}: {(question.Earlier is null ? "" : $"{question.Earlier} > ")}{question.Text}";
            var found = hits.Count == 0 ? "(none)" : string.Join(", ", hits.Select(hit => string.Create(CultureInfo.InvariantCulture, $"{hit.FileName}#{hit.Chunk} {hit.Score:F3}")));
            report.AppendLine(CultureInfo.InvariantCulture, $"{(right ? "ok" : "NO")} {line}\n     {found}");
            scores.Heard(found);
            scores.Check(line, right, question.Topic is null ? $"found {hits.Count}" : rank == 0 ? "not found" : $"came at {rank}");
        }

        report.AppendLine().AppendLine("Kind                     right   first  among the results");
        foreach (var (kind, count) in counts)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"{kind,-24} {count.Right,2}/{count.Total,-2}  {count.First,5}  {count.Among,5}");
        }

        await scores.ReportAsync(report);
        Assert.Empty(scores.Failures);
    }

    /// <summary>The results the chat would use (the default number), best first.</summary>
    private static async Task<List<Hit>> SearchAsync(HttpClient client, string question)
    {
        using var response = await client.PostAsJsonAsync(SearchPath, new { query = question }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Hits((await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("results"));
    }

    /// <summary>The passages the reply to the second message is given, best first.</summary>
    private static async Task<List<Hit>> ChatAsync(HttpClient client, string earlier, string question)
    {
        var first = await SendAsync(client, earlier, conversationId: null);
        var conversation = first.Single(sse => sse.Name == "conversation").Data.GetProperty("conversationId").GetGuid();
        return Hits((await SendAsync(client, question, conversation)).Single(sse => sse.Name == "sources").Data.GetProperty("sources"));
    }

    private static async Task<IReadOnlyList<SseEvent>> SendAsync(HttpClient client, string message, Guid? conversationId)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { conversationId, message }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
    }

    private static List<Hit> Hits(JsonElement passages) =>
    [
        .. passages.EnumerateArray().Select(hit => new Hit(
            hit.GetProperty("fileName").GetString()!,
            hit.GetProperty("chunkIndex").GetInt32(),
            hit.GetProperty("text").GetString()!,
            hit.GetProperty("score").GetDouble())),
    ];

    /// <summary>Always picks the documents, as only the search is measured here.</summary>
    private sealed class DocumentsPicker : IChatModel
    {
        public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            yield return new ChatTextDelta(request.Choice is null ? "Jawaban [1]." : """{"sumber": "dokumen"}""");
            yield return new ChatCompleted(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)));
        }
    }

    private sealed record Hit(string FileName, int Chunk, string Text, double Score);

    private sealed class Count(int total)
    {
        public int Total { get; } = total;

        public int Right { get; private set; }

        public int First { get; private set; }

        public int Among { get; private set; }

        public void Add(bool right, int rank)
        {
            Right += right ? 1 : 0;
            First += rank == 1 ? 1 : 0;
            Among += rank > 0 ? 1 : 0;
        }
    }
}
