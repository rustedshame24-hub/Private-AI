using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// A question without an answer keeps why it has none (design R4, section 6), found by the id its response had. What the
/// user is told is the same as before.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class UnansweredQuestionApiTests(PostgresFixture postgres)
{
    private static readonly GenerationStats Stats = new(promptTokens: 12, completionTokens: 2, duration: TimeSpan.FromSeconds(1));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_model_that_is_down_is_kept_as_the_reason()
    {
        postgres.SkipIfUnavailable();
        var down = new ChatModelException(ChatModelError.Unavailable, "Simulated failure.");
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Failing(down));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo" }, Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var trace = await TraceOfAsync(response);
        Assert.Equal(("Failed", "Unavailable"), (Text(trace, "outcome"), Text(trace, "failure")));
        Assert.Equal(JsonValueKind.Null, trace.GetProperty("reply_id").ValueKind);
        Assert.Equal(["pickSource"], Steps(trace)); // it did not get further
    }

    [Fact]
    public async Task A_failure_in_the_middle_of_a_reply_is_kept_as_the_reason()
    {
        postgres.SkipIfUnavailable();
        var crash = new ChatModelException(ChatModelError.Failed, "Simulated failure.");
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Failing(crash, "Hal"));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo", source = "chat" }, Ct);

        Assert.Equal("error", Sse.Parse(await response.Content.ReadAsStringAsync(Ct))[^1].Name);
        var trace = await TraceOfAsync(response);
        Assert.Equal(("Failed", "Failed", "chat"), (Text(trace, "outcome"), Text(trace, "failure"), Text(trace, "source")));
    }

    [Fact]
    public async Task A_reader_who_leaves_is_no_failure_and_can_go_on_in_the_same_conversation()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(postgres.ConnectionString, new ModelThatHangsOnce());
        using var client = api.CreateClient();
        JsonElement trace;
        Guid conversationId;

        using (var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat") { Content = JsonContent.Create(new { message = "Halo", source = "chat" }) })
        using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct))
        {
            await using (var body = await response.Content.ReadAsStreamAsync(Ct))
            {
                conversationId = await ReadUntilFirstTextAsync(body);
            }

            response.Dispose(); // what the browser does for "Stop"
            trace = await TraceOfAsync(response);
        }

        Assert.Equal(("Stopped", null), (Text(trace, "outcome"), Text(trace, "failure")));
        Assert.Equal(0, trace.GetProperty("problems").GetArrayLength());
        Assert.Equal(["prepare", "answer"], Steps(trace));

        using var next = await client.PostAsJsonAsync("/api/chat", new { conversationId, message = "Halo lagi", source = "chat" }, Ct);
        Assert.Equal("done", Sse.Parse(await next.Content.ReadAsStringAsync(Ct))[^1].Name);
        Assert.Equal("Answered", Text(await TraceOfAsync(next), "outcome"));
    }

    private static string? Text(JsonElement row, string column) => row.GetProperty(column).GetString();

    private static IEnumerable<string?> Steps(JsonElement trace) => trace.GetProperty("steps").EnumerateArray().Select(step => Text(step, "kind"));

    private static async Task<Guid> ReadUntilFirstTextAsync(Stream body)
    {
        using var reader = new StreamReader(body, leaveOpen: true);
        var read = "";
        while (!read.Contains("event: delta", StringComparison.Ordinal))
        {
            read += await reader.ReadLineAsync(Ct) + "\n";
        }

        var started = read.Split('\n').First(line => line.StartsWith("data: ", StringComparison.Ordinal))["data: ".Length..];
        return JsonSerializer.Deserialize<JsonElement>(started).GetProperty("conversationId").GetGuid();
    }

    private async Task<JsonElement> TraceOfAsync(HttpResponseMessage response) => Assert.Single(
        await RowsOfQuestion.TracesAsync(postgres.ConnectionString, Assert.Single(response.Headers.GetValues("X-Trace-Id")), Ct));

    /// <summary>Writes one piece of its first reply and then nothing, until it is stopped. Later replies are complete.</summary>
    private sealed class ModelThatHangsOnce : IChatModel
    {
        private int _asked;

        public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(
            ChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new ChatTextDelta("Hal");
            if (Interlocked.Increment(ref _asked) == 1)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            yield return new ChatTextDelta("o!");
            yield return new ChatCompleted(Stats);
        }
    }
}
