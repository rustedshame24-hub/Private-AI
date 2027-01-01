using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Persistence;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// A conversation longer than the model can see (ADR-0041), through the real API, its background worker and PostgreSQL: what was
/// said first is still there for the model, and only in the conversation it was said in.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class SummaryApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Said = "Aku Budi dari bagian Gudang, anggaranku 20 juta.";
    private const string Notes = "- Budi dari Gudang, anggaran 20 juta";

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(20);
    private static readonly FixedUser Ani = FixedUser.New();
    private static readonly FixedUser Beni = Ani.Colleague();

    private readonly SummarisingModel _model = new();
    private string? _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await postgres.CreateIsolatedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task What_no_longer_fits_is_sent_as_a_summary_to_nobody_else()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        using var beni = UserFromHeader.ClientOf(api, Beni);
        var id = await AskAsync(ani, Said);
        await WaitForSummaryAsync(api, id, messages: 2);

        await AskAsync(ani, "Siapa aku?", id);
        Assert.DoesNotContain("<notes>", _model.LastAnswered.Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(Said, _model.LastAnswered.Messages[1].Content);

        await AskAsync(ani, Long(), id);
        await AskAsync(ani, Long(), id);
        await AskAsync(ani, "Siapa aku?", id);

        Assert.DoesNotContain(_model.LastAnswered.Messages.Skip(1), message => message.Content == Said);
        Assert.Contains($"<notes>\n{Notes}\n", _model.LastAnswered.Messages[0].Content, StringComparison.Ordinal);

        var others = await AskAsync(beni, "Siapa aku?");
        await AskAsync(beni, Long(), others);
        await AskAsync(beni, Long(), others);
        await AskAsync(beni, "Siapa aku?", others);
        Assert.DoesNotContain(_model.LastAnswered.Messages, message => message.Content.Contains("Budi", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_deleted_conversation_leaves_no_summary_and_its_work_is_no_error()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi();
        using var ani = UserFromHeader.ClientOf(api, Ani);
        var id = await AskAsync(ani, Said);
        await WaitForSummaryAsync(api, id, messages: 2);

        using var deleted = await ani.DeleteAsync($"/api/conversations/{id}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Null(await SummaryAsync(api, id));
        var next = await AskAsync(ani, Said);
        await WaitForSummaryAsync(api, next, messages: 2);
    }

    private ApiTestHost CreateApi() =>
        new(
            _database!,
            _model,
            new Dictionary<string, string?> { ["Chat:SummariseAfter"] = "00:00:00" },
            configureServices: services => services.AddSingleton<IStartupFilter, UserFromHeader>(),
            summarises: true);

    /// <summary>More than half of what the model can see.</summary>
    private static string Long() => string.Concat(Enumerable.Repeat("kata ", 1200));

    private static async Task<Guid> AskAsync(HttpClient client, string message, Guid? conversationId = null)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { conversationId, message, source = "chat" }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("done", events[^1].Name);
        return events[0].Data.GetProperty("conversationId").GetGuid();
    }

    private static async Task WaitForSummaryAsync(ApiTestHost api, Guid conversationId, int messages)
    {
        var deadline = DateTimeOffset.UtcNow + WaitLimit;
        while ((await SummaryAsync(api, conversationId))?.MessageCount != messages)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The conversation was not summarised in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }
    }

    private static async Task<HistorySummary?> SummaryAsync(ApiTestHost api, Guid conversationId)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        return await db.Set<HistorySummary>().AsNoTracking().SingleOrDefaultAsync(summary => summary.ConversationId == conversationId, Ct);
    }

    /// <summary>Writes the notes when asked for a summary of what Ani said, and answers anything else.</summary>
    private sealed class SummarisingModel : IChatModel
    {
        private volatile ChatRequest? _lastAnswered;

        /// <summary>The last request that was not for a summary.</summary>
        public ChatRequest LastAnswered => _lastAnswered!;

        public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(
            ChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            var summarises = request.Messages[0].Content.StartsWith("You keep notes", StringComparison.Ordinal);
            if (!summarises)
            {
                _lastAnswered = request;
            }

            var isAnis = request.Messages.Any(message => message.Content.Contains("Budi", StringComparison.Ordinal));
            yield return new ChatTextDelta(!summarises ? "Baik." : isAnis ? Notes : "- Bertanya siapa dia");
            yield return new ChatCompleted(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)));
        }
    }
}
