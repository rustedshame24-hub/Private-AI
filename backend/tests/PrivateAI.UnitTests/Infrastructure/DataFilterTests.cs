using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Persistence;
using PrivateAI.Knowledge.Domain;
using PrivateAI.Learning.Domain;
using PrivateAI.Memory.Domain;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// Data is filtered by tenant and owner in one place, ChatDbContext, for every query (ADR-0024). These tests keep a
/// new table from being forgotten, and the filters from being skipped unnoticed.
/// </summary>
public sealed class DataFilterTests
{
    private static readonly IModel Model = CreateModel();

    [Fact]
    public void Every_table_is_filtered_or_only_reached_through_one_that_is()
    {
        var filters = Model.GetEntityTypes().ToDictionary(
            entity => entity.ClrType, entity => entity.GetDeclaredQueryFilters().Select(filter => filter.Key).Order().ToArray());

        Assert.Equal(12, filters.Count);
        Assert.Equal(["Owner", "Tenant"], filters[typeof(Conversation)]);
        Assert.Equal(["Deleting", "Tenant"], filters[typeof(KnowledgeDocument)]);
        Assert.Equal(["Tenant"], filters[typeof(AnswerReview)]); // Only decided about by who can see the question.
        Assert.Equal(["Tenant"], filters[typeof(TestQuestion)]); // Written for everyone who improves the answers.
        Assert.Equal(["Tenant"], filters[typeof(EvaluationRun)]);
        Assert.Equal(["Owner", "Tenant"], filters[typeof(MemoryNote)]);
        Assert.Equal(["Owner", "Tenant"], filters[typeof(MemoryProposal)]);
        Assert.Equal(["Owner", "Tenant"], filters[typeof(MemorySettings)]);
        Assert.Empty(filters[typeof(EvaluationResult)]); // Only read with its run.
        Assert.Empty(filters[typeof(Message)]); // Message has no DbSet: messages are only read with their conversation.
        Assert.Empty(filters[typeof(AnswerTrace)]); // The same for how a question was answered.
        Assert.Empty(filters[typeof(HistorySummary)]); // And for what the conversation was about.
        Assert.DoesNotContain(
            typeof(ChatDbContext).GetProperties(),
            property => property.PropertyType == typeof(DbSet<Message>)
                || property.PropertyType == typeof(DbSet<AnswerTrace>)
                || property.PropertyType == typeof(DbSet<HistorySummary>)
                || property.PropertyType == typeof(DbSet<EvaluationResult>));
    }

    /// <summary>
    /// Every exception is a background worker's: it looks up what an earlier run left unfinished, it removes the documents
    /// being deleted, and it builds the index again, which holds the documents of every tenant. Another looks up which conversations
    /// to summarise, and which to index: their ids, owners and number of messages, and then it acts as the owner.
    /// </summary>
    [Fact]
    public void Only_background_work_skips_a_filter()
    {
        var uses = Repository.SourceFiles(Repository.BackendSource)
            .SelectMany(file => File.ReadLines(file).Where(line => line.Contains(".IgnoreQueryFilters(", StringComparison.Ordinal)).Select(_ => Path.GetFileName(file)));

        Assert.Equal(
            [
                "ConversationReadOnlyRepository.cs", "ConversationReadOnlyRepository.cs",
                "KnowledgeDocumentReadOnlyRepository.cs", "KnowledgeDocumentRepository.cs", "KnowledgeDocumentRepository.cs",
            ],
            uses.Order());
    }

    private static IModel CreateModel()
    {
        using var db = new DesignTimeChatDbContextFactory().CreateDbContext([]);
        return db.Model;
    }
}
