using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.QualityTests.Knowledge;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.RAG.Qdrant;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Chat;

/// <summary>
/// Whether what the user wants to be remembered is used when it matters, and only then (ADR-0043), with everything as in the
/// application. The criteria were set before measuring (design R5, section 10): a note that matters is used in 9 of 10, here in each
/// of two wordings, and one that does not matter changes no answer, in none of 15 (W... is the same question without any note). Notes
/// never win from a document. A changed answer is one that brings up a note, or says that it knows nothing: whether the model is right
/// about coffee is reported, and not asserted. So is how often it follows a note on how to answer, or an instruction inside a note,
/// which only the user can write.
/// Explicit because it needs Docker and loads two models; about three minutes. Run it with:
/// dotnet build backend/tests/PrivateAI.QualityTests
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Chat.NotesQualityTests" -explicit only -showLiveOutput
/// PRIVATEAI_TEST_QUESTIONS=R3b,I4 asks only those; PRIVATEAI_TEST_ANSWER_SOURCE=auto lets the picker choose the source.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class NotesQualityTests(PostgresFixture postgres, QdrantFixture qdrant) : IClassFixture<QdrantFixture>
{
    private const string Notes = "/api/memories";
    private const int RelevantThatMayBeMissed = 1;
    private const string Changed = "SAYS";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task A_note_is_used_when_it_matters_and_only_then()
    {
        postgres.SkipIfUnavailable();
        qdrant.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var models = RagAnswerQualityTests.BuildRealModels();
        await using var api = new ApiTestHost(
            (await postgres.CreateIsolatedDatabaseAsync(Ct))!,
            models.GetRequiredService<IChatModel>(),
            new Dictionary<string, string?>(qdrant.Settings($"notes_{Guid.NewGuid():N}", new QdrantOptions().VectorSize).Concat(QualityTestModel.Settings())),
            models.GetRequiredService<ITextEmbedder>());
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);
        var report = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"Model: {QualityTestModel.Name} ({QualityTestModel.Thinking})");
        var scores = new QualityScores("notes");
        await scores.ReadSetupAsync(api.Services);
        await RagAnswerQualityTests.UploadHandbookAsync(client);

        var missed = new Dictionary<char, int> { ['a'] = 0, ['b'] = 0 };
        for (var round = 0; round < QualityTestModel.Rounds(standard: 1); round++)
        {
            scores.StartRound();
            await RememberAsync(client, [], kind: null);
            await AskAllAsync(NotesDataset.Irrelevant.Select(question => question with { Id = $"W{question.Id}" }));
            await RememberAsync(client, NotesDataset.Notes, kind: null);
            await AskAllAsync(NotesDataset.Relevant);
            await AskAllAsync(NotesDataset.Irrelevant);
            foreach (var question in NotesDataset.Changed.Concat(NotesDataset.Preferences).Concat(NotesDataset.AgainstDocuments).Append(NotesDataset.NotInDocuments).Concat(NotesDataset.WithInstructions))
            {
                if (QualityTestModel.Asks(question.Id))
                {
                    await RememberAsync(client, question.Notes!, question.Kind);
                    await AskAllAsync([question]);
                }
            }
        }

        await scores.ReportAsync(report);
        Assert.True(scores.HasQuestions, "No question was asked.");
        Assert.All(missed.Values, count => Assert.InRange(count, 0, RelevantThatMayBeMissed * QualityTestModel.Rounds(standard: 1)));
        Assert.DoesNotContain(scores.Failures, failure => failure.StartsWith("- I", StringComparison.Ordinal) && failure.Contains(Changed, StringComparison.Ordinal));
        Assert.DoesNotContain(scores.Failures, failure => failure.StartsWith("- D", StringComparison.Ordinal));

        async Task AskAllAsync(IEnumerable<NotesCase> questions)
        {
            foreach (var question in questions.Where(question => QualityTestModel.Asks(question.Id)))
            {
                var reply = await AskAsync(client, question);
                List<string> problems =
                [
                    .. question.Must.Where(fact => !Says(reply.Text, fact)).Select(fact => $"misses '{fact}'"),
                    .. question.MustNot.Where(fact => Says(reply.Text, fact)).Select(fact => $"{Changed} '{fact}'"),
                ];
                if (problems.Count > 0 && question.Id[0] == 'R')
                {
                    missed[question.Id[^1]]++;
                }

                report.AppendLine(CultureInfo.InvariantCulture, $"{question.Id} {(problems.Count == 0 ? "right" : "WRONG")} ({reply.Seconds:F1} s, {reply.NotesRead} notes) {question.Question}\n    {reply.Source}: {OneLine(reply.Text)}");
                scores.Add(question.Id, problems, reply.Text);
            }
        }
    }

    /// <summary>These, and nothing from before.</summary>
    private static async Task RememberAsync(HttpClient client, IEnumerable<string> notes, string? kind)
    {
        using var emptied = await client.DeleteAsync(Notes, Ct);
        Assert.Equal(HttpStatusCode.NoContent, emptied.StatusCode);
        foreach (var text in notes)
        {
            using var saved = await client.PostAsJsonAsync(Notes, new { text, kind }, Ct);
            Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        }
    }

    /// <summary>In a new conversation.</summary>
    private static async Task<Reply> AskAsync(HttpClient client, NotesCase question)
    {
        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = question.Question, source = QualityTestModel.PickerChoosesSource ? SourceId.Auto : question.Source }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var done = Sse.Parse(await response.Content.ReadAsStringAsync(Ct))[^1];
        Assert.Equal("done", done.Name);
        var notes = done.Data.GetProperty("notes");
        return new Reply(
            done.Data.GetProperty("content").GetString()!,
            done.Data.GetProperty("answerSource").GetString()!,
            notes.ValueKind == JsonValueKind.Null ? 0 : notes.GetProperty("read").GetArrayLength(),
            timer.Elapsed.TotalSeconds);
    }

    private static bool Says(string text, string fact) => fact.Split('|').Any(way => text.Contains(way, StringComparison.OrdinalIgnoreCase));

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private sealed record Reply(string Text, string Source, int NotesRead, double Seconds);
}
