using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Persistence;

/// <summary>Summaries on PostgreSQL. Each "request" has its own scope, like the API and its background worker.</summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class HistorySummaryRepositoryTests(PostgresFixture postgres)
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_summary_is_saved_with_its_conversation_and_later_replaced()
    {
        postgres.SkipIfUnavailable();
        var conversation = await SavedAsync();

        await ChangeAsync(conversation.Id, loaded => loaded.SummariseFirst(1, "- PC untuk AI", [], ChatModel, T0.AddHours(1)));
        var first = await LoadAsync(conversation.Id);
        await ChangeAsync(conversation.Id, loaded => loaded.SummariseFirst(2, "- PC untuk AI, RTX 4070 Ti", ["Apa itu VRAM?", "Dokumen: aturan \"lembur\""], "qwen3:8b", T0.AddHours(2)));
        var second = await LoadAsync(conversation.Id);

        Assert.Equal((1, "- PC untuk AI", ChatModel, T0.AddHours(1)), Values(first!.Summary));
        Assert.Equal((2, "- PC untuk AI, RTX 4070 Ti", "qwen3:8b", T0.AddHours(2)), Values(second!.Summary));
        Assert.Equal(["Apa itu VRAM?", "Dokumen: aturan \"lembur\""], second.Summary!.Asked);
        Assert.Equal(T0, second.UpdatedAt); // it did not move in the list
    }

    /// <summary>The worker asks without a user, and is told whose each one is.</summary>
    [Fact]
    public async Task Unsummarised_conversations_of_every_user_are_found_the_latest_first()
    {
        postgres.SkipIfUnavailable();
        var (ani, citra) = (FixedUser.New(), FixedUser.New());
        var older = await SavedAsync(ani, T0);
        var newer = await SavedAsync(citra, T0.AddDays(1));
        var summarised = await SavedAsync();
        await ChangeAsync(summarised.Id, loaded => loaded.SummariseFirst(2, "- PC", [], ChatModel, T0));
        var continued = await SavedAsync();
        await ChangeAsync(continued.Id, loaded =>
        {
            loaded.SummariseFirst(2, "- PC", [], ChatModel, T0);
            loaded.AddUserMessage("Lanjut", T0.AddDays(2));
        });

        await using var scope = postgres.Services.CreateAsyncScope();
        var found = await scope.ServiceProvider.GetRequiredService<IConversationReadOnlyRepository>().ListUnsummarisedAsync(Ct);

        Guid[] mine = [older.Id, newer.Id, summarised.Id, continued.Id];
        Assert.Equal([continued.Id, newer.Id, older.Id], found.Select(conversation => conversation.Id).Where(mine.Contains));
        var ofCitra = found.Single(conversation => conversation.Id == newer.Id);
        Assert.Equal((citra.UserId, citra.TenantId, T0.AddDays(1)), (ofCitra.OwnerId, ofCitra.TenantId, ofCitra.LastMessageAt));
    }

    /// <summary>What finds conversations again compares these with what it has, without reading any message.</summary>
    [Fact]
    public async Task The_versions_of_every_user_s_conversations_are_listed_as_reading_them_would_say()
    {
        postgres.SkipIfUnavailable();
        var ani = FixedUser.New();
        var (ofAni, summarised) = (await SavedAsync(ani), await SavedAsync());
        await ChangeAsync(summarised.Id, loaded => loaded.SummariseFirst(1, "- PC", [], ChatModel, T0));

        await using var scope = postgres.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IConversationReadOnlyRepository>();
        var versions = await repository.ListVersionsAsync(Ct);

        Assert.Equal(new SavedConversationVersion(ofAni.Id, ani.UserId, ani.TenantId, 2, 0), versions.Single(saved => saved.ConversationId == ofAni.Id));
        Assert.Equal(
            SavedConversationVersion.Of((await repository.GetAsync(summarised.Id, Ct))!),
            versions.Single(saved => saved.ConversationId == summarised.Id));
        Assert.Equal("2/1", versions.Single(saved => saved.ConversationId == summarised.Id).Version);
    }

    /// <summary>Summarising takes seconds, and the user may delete the conversation meanwhile.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_summary_of_a_conversation_deleted_meanwhile_is_refused_as_that(bool wasSummarisedBefore)
    {
        postgres.SkipIfUnavailable();
        var conversation = await SavedAsync();
        if (wasSummarisedBefore)
        {
            await ChangeAsync(conversation.Id, loaded => loaded.SummariseFirst(1, "- PC", [], ChatModel, T0));
        }

        await using var work = postgres.Services.CreateAsyncScope();
        var summarised = await work.ServiceProvider.GetRequiredService<IConversationRepository>().GetAsync(conversation.Id, Ct);
        summarised!.SummariseFirst(2, "- PC untuk AI", [], ChatModel, T0);
        await using (var request = postgres.Services.CreateAsyncScope())
        {
            Assert.True(await request.ServiceProvider.GetRequiredService<IConversationRepository>().DeleteAsync(conversation.Id, Ct));
        }

        var refused = await Assert.ThrowsAsync<ConversationDeletedException>(
            () => work.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct));

        Assert.Equal(conversation.Id, refused.ConversationId);
        Assert.Null(await LoadAsync(conversation.Id));
    }

    /// <summary>The user writes on while the beginning is summarised: neither gets in the way of the other.</summary>
    [Fact]
    public async Task A_message_sent_while_the_conversation_is_summarised_is_no_conflict()
    {
        postgres.SkipIfUnavailable();
        var conversation = await SavedAsync();
        await using var work = postgres.Services.CreateAsyncScope();
        var summarised = await work.ServiceProvider.GetRequiredService<IConversationRepository>().GetAsync(conversation.Id, Ct);

        await ChangeAsync(conversation.Id, loaded => loaded.AddUserMessage("Lanjut", T0.AddMinutes(1)));
        summarised!.SummariseFirst(2, "- PC untuk AI", [], ChatModel, T0.AddMinutes(2));
        await work.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);

        var loaded = await LoadAsync(conversation.Id);
        Assert.Equal((3, 2, 1), (loaded!.Messages.Count, loaded.Summary!.MessageCount, loaded.NotSummarised));
        Assert.Equal(T0.AddMinutes(1), loaded.UpdatedAt);
    }

    private static (int, string, string?, DateTimeOffset) Values(HistorySummary? summary) =>
        (summary!.MessageCount, summary.Facts, summary.Model, summary.WrittenAt);

    private async Task<Conversation> SavedAsync(ICurrentUser? owner = null, DateTimeOffset? at = null)
    {
        var conversation = Conversation.Start(owner?.UserId ?? DefaultIdentity.User, owner?.TenantId ?? DefaultIdentity.Tenant, "PC apa untuk AI?", at ?? T0);
        conversation.AddAssistantMessage("RTX 4070 Ti.", ChatModel, new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), at ?? T0);
        await using var scope = postgres.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IConversationRepository>().Add(conversation);
        await scope.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);
        return conversation;
    }

    private async Task ChangeAsync(Guid id, Action<Conversation> change)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        change((await scope.ServiceProvider.GetRequiredService<IConversationRepository>().GetAsync(id, Ct))!);
        await scope.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);
    }

    private async Task<Conversation?> LoadAsync(Guid id)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IConversationRepository>().GetAsync(id, Ct);
    }
}
