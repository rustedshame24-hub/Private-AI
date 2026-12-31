using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Evaluating;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// The <c>evaluate</c> command on the API's own services and PostgreSQL, with a scripted chat model (design R4, section 9).
/// How it is started is in <see cref="CommandProcessTests"/>.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class EvaluateCommandTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Path = "/api/test-questions";
    private const string Leave = "Berapa hari cuti tahunan?";
    private const string Overtime = "Berapa jam lembur sehari?";

    private static readonly GenerationStats Stats = new(promptTokens: 12, completionTokens: 2, duration: TimeSpan.FromSeconds(1));

    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Two_runs_show_which_question_a_change_made_better()
    {
        postgres.SkipIfUnavailable();
        await MakeTestsAsync(null, (Leave, "14 hari"), (Overtime, "4 jam"));
        await using (var api = Api("14 hari.", "3 jam.", "14 hari.", "3 jam."))
        {
            var (exitCode, report) = await EvaluateAsync(api, "--rounds", "2");

            Assert.StartsWith("2 test question(s), 2 round(s)\n  model llama3.1:8b-instruct-q4_K_M, temperature ", report, StringComparison.Ordinal);
            Assert.Contains($"  right  {Leave} (", report, StringComparison.Ordinal);
            Assert.Contains($"  WRONG  {Overtime} (", report, StringComparison.Ordinal);
            Assert.Contains("         does not say \"4 jam\"\n         answer: 3 jam.\n", report, StringComparison.Ordinal);
            Assert.EndsWith("\nRun 1: 2 of 4 right. Compare it with an earlier one: evaluate compare <run> 1\n", report, StringComparison.Ordinal);
            Assert.Equal(0, exitCode);
        }

        await using (var changed = Api("12 hari.", "4 jam."))
        {
            Assert.Equal(0, (await EvaluateAsync(changed)).ExitCode);

            var (exitCode, report) = await EvaluateAsync(changed, "compare", "1", "2");

            Assert.StartsWith("run 1, ", report, StringComparison.Ordinal);
            Assert.EndsWith(
                $"""

                Answered with something else
                  nothing: what differs is chance, or the data behind the answers

                Better: 1
                  0/2 -> 1/1  {Overtime}

                Worse: 1
                  2/2 -> 0/1  {Leave}
                         does not say "14 hari"
                         answer: 12 hari.

                Still wrong: 0

                Right in both: 0

                """.ReplaceLineEndings("\n"),
                report,
                StringComparison.Ordinal);
            Assert.Equal(0, exitCode);

            var (_, list) = await EvaluateAsync(changed, "list");
            Assert.Matches(@"^Run 2, .*: 1 of 2 right\n  model .*\nRun 1, .*: 2 of 4 right, 2 rounds\n", list);
        }
    }

    /// <summary>The page shows it, so that whoever wrote the question sees whether the answer or the question is wrong.</summary>
    [Fact]
    public async Task The_last_result_is_shown_with_its_question_and_deleted_with_it()
    {
        postgres.SkipIfUnavailable();
        await MakeTestsAsync(null, (Leave, "14 hari"));
        await using var api = Api("14 hari.", "12 hari.");
        using var client = api.CreateClient();
        Assert.Equal(JsonValueKind.Null, Assert.Single(await ListAsync(client)).GetProperty("lastResult").ValueKind);

        await EvaluateAsync(api);
        await EvaluateAsync(api);

        var question = Assert.Single(await ListAsync(client));
        var result = question.GetProperty("lastResult");
        Assert.Equal((2, 0, 1, "12 hari."), (result.GetProperty("run").GetInt32(), result.GetProperty("right").GetInt32(), result.GetProperty("asked").GetInt32(), result.GetProperty("answer").GetString()));
        var mistake = Assert.Single(result.GetProperty("mistakes").EnumerateArray());
        Assert.Equal(("missingWords", "14 hari"), (mistake.GetProperty("kind").GetString(), mistake.GetProperty("detail").GetString()));

        using var deleted = await client.DeleteAsync($"{Path}/{question.GetProperty("id").GetGuid()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal((0, "There are no runs yet. Start one with: evaluate\n"), await EvaluateAsync(api, "list"));
    }

    [Fact]
    public async Task A_test_question_is_asked_after_the_one_before_it_and_makes_no_conversation()
    {
        postgres.SkipIfUnavailable();
        await MakeTestsAsync(before: "Ada aturan cuti?", (Leave, "14 hari"));
        var model = Model("Menurut SOP.", "14 hari.");
        await using var api = new ApiTestHost(_database!, model);
        using var client = api.CreateClient();

        var (exitCode, report) = await EvaluateAsync(api);

        Assert.Contains($"  right  Ada aturan cuti? -> {Leave} (", report, StringComparison.Ordinal);
        Assert.Equal(0, exitCode);
        Assert.Equal(["Ada aturan cuti?", "Menurut SOP.", Leave], model.LastRequest!.Messages.TakeLast(3).Select(message => message.Content));
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/conversations", Ct)).EnumerateArray());
    }

    [Fact]
    public async Task Without_an_answer_there_is_no_run()
    {
        postgres.SkipIfUnavailable();
        await MakeTestsAsync(null, (Leave, "14 hari"));
        await using var down = new ApiTestHost(
            _database!, ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "The model server is not running.")));
        var (exitCode, report) = await EvaluateAsync(down);

        Assert.Contains("         no answer: Unavailable\n", report, StringComparison.Ordinal);
        Assert.EndsWith("\nNo question got an answer, so nothing was saved.\n", report, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
        Assert.Equal((1, "There is no run 1. See: evaluate list\n"), await EvaluateAsync(down, "compare", "1", "2"));
    }

    [Fact]
    public async Task Without_test_questions_it_says_how_to_make_one()
    {
        postgres.SkipIfUnavailable();
        await using var api = Api("Halo.");

        var (exitCode, report) = await EvaluateAsync(api);

        Assert.StartsWith("There are no test questions yet. Make one of an answer on the page Tinjauan", report, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    /// <summary>Every question is asked twice: which source it is for, as nobody picks one, and then the question itself.</summary>
    private static ScriptedChatModel Model(params string[] answers) =>
        ScriptedChatModel.Rounds([.. answers.SelectMany(answer => new[] { Says("""{"sumber": "chat"}"""), Says(answer) })]);

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    /// <summary>The API with a model that gives these answers, one per question.</summary>
    private ApiTestHost Api(params string[] answers) => new(_database!, Model(answers));

    /// <summary>The way a person does: of an answer that was rated wrong. Its conversation is deleted afterwards.</summary>
    private async Task MakeTestsAsync(string? before, params (string Question, string MustSay)[] questions)
    {
        await using var api = new ApiTestHost(_database!, ScriptedChatModel.Replying(Stats, "Halo."));
        using var client = api.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo?", source = "chat" }, Ct);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct)).ToList();
        var conversation = events[0].Data.GetProperty("conversationId").GetGuid();
        using var rated = await client.PutAsJsonAsync(
            $"/api/conversations/{conversation}/messages/{events[^1].Data.GetProperty("id").GetGuid()}/rating", new { verdict = "wrong" }, Ct);
        Assert.Equal(HttpStatusCode.OK, rated.StatusCode);
        foreach (var (question, mustSay) in questions)
        {
            string[] words = [mustSay];
            using var created = await client.PostAsJsonAsync(
                Path, new { questionId = events[0].Data.GetProperty("userMessageId").GetGuid(), question, before, source = "chat", mustSay = words }, Ct);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using var deleted = await client.DeleteAsync($"/api/conversations/{conversation}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<JsonElement>(Path, Ct)).EnumerateArray()];

    private static async Task<(int ExitCode, string Report)> EvaluateAsync(ApiTestHost api, params string[] args)
    {
        await using var output = new StringWriter();
        var configuration = api.Services.GetRequiredService<IConfiguration>();
        var customer = CustomerFolder.Load(configuration, configuration["Customer:Folder"]!);

        var exitCode = await EvaluateCommand.From([EvaluateRequest.Name, .. args], output)!.RunAsync(api.Services, customer, Ct);

        return (exitCode, output.ToString().ReplaceLineEndings("\n"));
    }
}
