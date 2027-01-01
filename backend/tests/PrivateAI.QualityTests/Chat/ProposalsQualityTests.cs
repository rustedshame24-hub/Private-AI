using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.QualityTests.Knowledge;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Chat;

/// <summary>
/// Whether what is proposed to be remembered is worth it, and how much of what is worth it is proposed (ADR-0044). Only the reply
/// before it is not written by the model, as a proposal does not depend on it. The criteria were set before measuring (design R5,
/// section 10): at most 1 in 10 proposals is wrong, and 7 of 10 things worth remembering are proposed. They hold for the list that was
/// never used to choose or improve anything; the others are only reported.
/// With qwen3:8b they hold, with llama3.1:8b 6 of 39 proposals were wrong (2027-01-01).
/// Explicit because it needs Docker and loads two models; two to four minutes, as it asks at temperature 0 and only once. Run it with:
/// dotnet build backend/tests/PrivateAI.QualityTests
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Chat.ProposalsQualityTests" -explicit only -showLiveOutput
/// PRIVATEAI_TEST_QUESTIONS=A3,BN5 asks only those.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ProposalsQualityTests(PostgresFixture postgres)
{
    private const double MostThatMayBeWrong = 0.1;
    private const double LeastToBeFound = 0.7;
    private const string Memories = "/api/memories";

    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task What_is_proposed_is_worth_remembering()
    {
        postgres.SkipIfUnavailable();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        using var models = RagAnswerQualityTests.BuildRealModels();
        await using var api = new ApiTestHost(
            (await postgres.CreateIsolatedDatabaseAsync(Ct))!,
            models.GetRequiredService<IChatModel>(),
            QualityTestModel.Settings(),
            models.GetRequiredService<ITextEmbedder>());
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);
        var report = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"Model: {QualityTestModel.Name} ({QualityTestModel.Thinking})");
        var scores = new QualityScores("proposals");
        await scores.ReadSetupAsync(api.Services);
        scores.StartRound();

        await MeasureAsync("To choose with", ProposalsDataset.ToChooseWith);
        await MeasureAsync("To improve with", ProposalsDataset.ToImproveWith);
        await MeasureAsync("To improve again with", ProposalsDataset.ToImproveAgainWith);
        await MeasureAsync("To compare models with", ProposalsDataset.ToCompareModelsWith);
        await MeasureAsync("To choose the question with", ProposalsDataset.ToChooseTheQuestionWith);
        await MeasureAsync("To find rules with", ProposalsDataset.ToFindRulesWith);
        var judged = await MeasureAsync("To judge", ProposalsDataset.ToJudge);

        await scores.ReportAsync(report);
        Assert.True(scores.HasQuestions, "No question was asked.");
        Assert.InRange(judged.Wrong, 0, MostThatMayBeWrong * judged.Proposed);
        Assert.InRange(judged.Found, LeastToBeFound * judged.Worth, judged.Worth);

        async Task<Measured> MeasureAsync(string name, IReadOnlyList<ProposalCase> cases)
        {
            var measured = new Measured(0, 0, 0, 0);
            foreach (var message in cases.Where(message => QualityTestModel.Asks(message.Id)))
            {
                var (proposal, seconds) = await ProposeAsync(api, client, message.Message);
                var text = proposal?.GetProperty("text").GetString();
                var isRight = text is not null && message.Holds is { } words && words.Split(' ').All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
                measured = new Measured(
                    measured.Proposed + (text is null ? 0 : 1), measured.Wrong + (text is null || isRight ? 0 : 1), measured.Found + (isRight ? 1 : 0), measured.Worth + (message.Holds is null ? 0 : 1));
                string[] problems = isRight || (text is null && message.Holds is null) ? [] : [text is null ? "not proposed" : "WRONGLY proposed"];
                var kind = proposal?.GetProperty("kind").GetString();
                var otherKind = isRight && kind != message.Kind ? $", and not {message.Kind}" : "";
                report.AppendLine(CultureInfo.InvariantCulture, $"{message.Id} {(problems.Length == 0 ? "right" : problems[0])} ({seconds:F1} s) {message.Message}\n    {text ?? "-"} {(kind is null ? "" : $"({kind}{otherKind})")}");
                scores.Add(message.Id, problems, text ?? "-");
            }

            report.AppendLine(CultureInfo.InvariantCulture, $"=== {name}: {measured.Proposed} proposed, {measured.Wrong} wrong; {measured.Found} of {measured.Worth} found");
            return measured;
        }
    }

    /// <summary>In a new conversation, and with nothing proposed before.</summary>
    private static async Task<(JsonElement? Proposal, double Seconds)> ProposeAsync(ApiTestHost api, HttpClient client, string message)
    {
        var conversation = Conversation.Start(DefaultIdentity.User, DefaultIdentity.Tenant, message, T0);
        var reply = conversation.AddAssistantMessage(
            "Baik.", QualityTestModel.Name, new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), T0, answerSource: BuiltInSources.Chat);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IConversationRepository>().Add(conversation);
            await scope.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);
        }

        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync($"{Memories}/proposals", new { conversationId = conversation.Id, replyId = reply.Id }, Ct);
        var seconds = timer.Elapsed.TotalSeconds;
        JsonElement? proposal = response.StatusCode == HttpStatusCode.NoContent ? null : await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(Ct);
        using var emptied = await client.DeleteAsync(Memories, Ct);
        Assert.Equal(HttpStatusCode.NoContent, emptied.StatusCode);
        return (proposal, seconds);
    }

    private sealed record Measured(int Proposed, int Wrong, int Found, int Worth);
}
