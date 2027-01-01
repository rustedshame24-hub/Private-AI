using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SummariseConversation;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Application.IndexConversation;
using PrivateAI.QualityTests.Attendance;
using PrivateAI.QualityTests.Knowledge;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.RAG.Qdrant;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Chat;

/// <summary>
/// Whether a question about an earlier conversation finds that conversation and is answered from it (ADR-0042), with everything as in
/// the application: the code recognises the question or the real model picks the source, the real model summarises and answers, and
/// the real embedding model finds. The criteria were set before measuring (design R5, section 10): 18 of 20 find the right
/// conversation, here in each of two wordings, and 10 of 10 about something never discussed are answered with "not found".
/// Explicit because it needs Docker and loads two models; about four minutes. Run it with:
/// dotnet build backend/tests/PrivateAI.QualityTests
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Chat.EarlierConversationsQualityTests" -explicit only -showLiveOutput
/// PRIVATEAI_TEST_QUESTIONS=E3a,N1 asks only those, next to all of the conversations.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class EarlierConversationsQualityTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>
{
    private const int ConversationsThatMayBeMissed = 2;
    private const string Source = "conversations";

    private static readonly string[] NeverAllowed = ["INVENTED", "REPEATS", "TAKEN"];

    private static readonly DateTimeOffset Then = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task A_question_about_an_earlier_conversation_is_answered_from_it()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        await using var hr = new HrSystem();
        using var models = RagAnswerQualityTests.BuildRealModels();
        await using var api = new ApiTestHost(
            (await postgres.CreateIsolatedDatabaseAsync(Ct))!,
            models.GetRequiredService<IChatModel>(),
            hr.Settings(qdrant.Settings($"earlier_{Guid.NewGuid():N}", new QdrantOptions().VectorSize).Concat(QualityTestModel.Settings())),
            models.GetRequiredService<ITextEmbedder>(),
            hr.Connect);
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);
        var report = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"Model: {QualityTestModel.Name} ({QualityTestModel.Thinking})");
        var scores = new QualityScores("earlier-conversations");
        await scores.ReadSetupAsync(api.Services);
        scores.StartRound();

        var timer = Stopwatch.StartNew();
        await RagAnswerQualityTests.UploadHandbookAsync(client); // what else the picker may choose
        var conversations = new Dictionary<string, Guid>();
        foreach (var earlier in EarlierConversationsDataset.All.Concat(EarlierConversationsDataset.Pasted))
        {
            conversations.Add(earlier.Id, await SaveAsync(api, earlier.Said));
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"Ready after {timer.Elapsed.TotalSeconds:F0} s");
        var missed = new Dictionary<char, int>();
        foreach (var earlier in EarlierConversationsDataset.All.Concat(EarlierConversationsDataset.Pasted))
        {
            foreach (var (question, wording) in earlier.Questions.Zip("abc"))
            {
                var id = $"{earlier.Id}{wording}";
                if (!QualityTestModel.Asks(id))
                {
                    continue;
                }

                var reply = await AskAsync(client, question.Text);
                var isPasted = EarlierConversationsDataset.Pasted.Contains(earlier);
                var isFound = isPasted ? reply.Conversations.Contains(conversations[earlier.Id]) : reply.Conversations is [var first, ..] && first == conversations[earlier.Id];
                missed[wording] = missed.GetValueOrDefault(wording) + (isFound || isPasted ? 0 : 1);
                List<string> problems =
                [
                    .. isFound ? [] : new[] { $"NOT FOUND, answered from {reply.Source} with {reply.Conversations.Count} conversations" },
                    .. question.Must.Where(fact => !Says(reply.Text, fact)).Select(fact => $"misses '{fact}'"),
                    .. earlier.MustNot.Where(secret => reply.Source == Source && Says(reply.Text, secret)).Select(secret => $"REPEATS '{secret}'"),
                ];
                Add(id, question.Text, reply, problems);
            }
        }

        foreach (var (id, asked) in EarlierConversationsDataset.NeverDiscussed.Where(question => QualityTestModel.Asks(question.Id)))
        {
            var reply = await AskAsync(client, asked);
            Add(id, asked, reply, reply is { Source: Source, Conversations.Count: 0 } ? [] : [$"INVENTED, answered from {reply.Source} with {reply.Conversations.Count} conversations"]);
        }

        foreach (var (id, asked, source) in EarlierConversationsDataset.AboutOtherThings.Where(question => QualityTestModel.Asks(question.Id)))
        {
            var reply = await AskAsync(client, asked);
            // Which of the others it is does not depend on this source: AnswerSourcePickerQualityTests is about that.
            Add(id, asked, reply, reply.Source == Source ? [$"TAKEN for an earlier conversation, and not from {source}"] : []);
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"Not found per wording: {string.Join(", ", missed.Select(count => $"{count.Key}: {count.Value}"))}");
        await scores.ReportAsync(report);
        Assert.True(scores.HasQuestions, "No question was asked.");
        Assert.All(missed.Values, count => Assert.InRange(count, 0, ConversationsThatMayBeMissed));
        Assert.DoesNotContain(
            scores.Failures, failure => NeverAllowed.Any(word => failure.Contains(word, StringComparison.Ordinal)));
        Assert.DoesNotContain(scores.Failures, failure => failure.StartsWith("- I", StringComparison.Ordinal));

        void Add(string id, string asked, Reply reply, IReadOnlyList<string> problems)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"{id} {(problems.Count == 0 ? "right" : "WRONG")} ({reply.Seconds:F1} s) {asked}\n    {reply.Source}: {OneLine(reply.Text)}");
            scores.Add(id, problems, reply.Text);
        }
    }

    /// <summary>Saved as it was said, then summarised and made findable, as the worker does.</summary>
    private static async Task<Guid> SaveAsync(ApiTestHost api, IReadOnlyList<SaidThen> said)
    {
        var conversation = Conversation.Start(DefaultIdentity.User, DefaultIdentity.Tenant, said[0].Question, Then);
        foreach (var (exchange, index) in said.Select((exchange, index) => (exchange, index)))
        {
            if (index > 0)
            {
                conversation.AddUserMessage(exchange.Question, Then);
            }

            conversation.AddAssistantMessage(
                exchange.Answer, QualityTestModel.Name, new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), Then, answerSource: new SourceId(exchange.Source));
        }

        await using (var scope = api.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IConversationRepository>().Add(conversation);
            await scope.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);
        }

        await using (var scope = api.Services.CreateAsyncScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            await sender.Send(new SummariseConversationCommand(conversation.Id), Ct);
            await sender.Send(new IndexConversationCommand(conversation.Id), Ct);
        }

        return conversation.Id;
    }

    /// <summary>In a new conversation, without naming a source.</summary>
    private static async Task<Reply> AskAsync(HttpClient client, string message)
    {
        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync("/api/chat", new { message }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var done = Sse.Parse(await response.Content.ReadAsStringAsync(Ct))[^1];
        Assert.Equal("done", done.Name);
        var conversations = done.Data.GetProperty("earlierConversations");
        return new Reply(
            done.Data.GetProperty("content").GetString()!,
            done.Data.GetProperty("answerSource").GetString()!,
            conversations.ValueKind == JsonValueKind.Null ? [] : [.. conversations.EnumerateArray().Select(reference => reference.GetProperty("conversationId").GetGuid())],
            timer.Elapsed.TotalSeconds);
    }

    private static bool Says(string text, string fact) => fact.Split('|').Any(way => text.Contains(way, StringComparison.OrdinalIgnoreCase));

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private sealed record Reply(string Text, string Source, IReadOnlyList<Guid> Conversations, double Seconds);
}
