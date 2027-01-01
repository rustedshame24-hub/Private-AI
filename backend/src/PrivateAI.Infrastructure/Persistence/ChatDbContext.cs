using Microsoft.EntityFrameworkCore;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Domain;
using PrivateAI.Learning.Domain;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// EF Core session for the application's tables: chat history, knowledge documents, reviewed answers, test questions,
/// evaluation runs and what users want to be remembered.
/// One instance per HTTP request (scoped).
/// </summary>
/// <remarks>
/// Every query only sees the current user's data: a conversation and a note are their owner's, a document is its tenant's
/// (ADR-0024), and so are what was decided about an answer, the test questions and their runs. A document that is being deleted is hidden
/// from everyone. The filters are here, not in the repositories, so that a query written later cannot forget them.
/// They also apply to ExecuteDelete and ExecuteUpdate. Skipping one takes IgnoreQueryFilters with its name.
/// </remarks>
public sealed class ChatDbContext(DbContextOptions<ChatDbContext> options, ICurrentUser user) : DbContext(options)
{
    internal const string OwnerFilter = "Owner";
    internal const string TenantFilter = "Tenant";
    internal const string DeletingFilter = "Deleting";

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();

    public DbSet<AnswerReview> AnswerReviews => Set<AnswerReview>();

    public DbSet<TestQuestion> TestQuestions => Set<TestQuestion>();

    public DbSet<EvaluationRun> EvaluationRuns => Set<EvaluationRun>();

    public DbSet<MemoryNote> MemoryNotes => Set<MemoryNote>();

    public DbSet<MemoryProposal> MemoryProposals => Set<MemoryProposal>();

    public DbSet<MemorySettings> MemorySettings => Set<MemorySettings>();

    // Read by the filters at every query. EF Core builds the model once and then puts the querying context in their place.
    private UserId CurrentUserId => user.UserId;

    private TenantId CurrentTenantId => user.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // Picks up every IEntityTypeConfiguration in this assembly (conversations, messages, summaries, knowledge documents, reviews, test questions, runs, notes, proposals).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChatDbContext).Assembly);

        modelBuilder.Entity<Conversation>()
            .HasQueryFilter(TenantFilter, conversation => conversation.TenantId == CurrentTenantId)
            .HasQueryFilter(OwnerFilter, conversation => conversation.OwnerId == CurrentUserId);
        modelBuilder.Entity<KnowledgeDocument>()
            .HasQueryFilter(TenantFilter, document => document.TenantId == CurrentTenantId)
            .HasQueryFilter(DeletingFilter, document => document.Status != DocumentStatus.Deleting);
        modelBuilder.Entity<AnswerReview>()
            .HasQueryFilter(TenantFilter, review => review.TenantId == CurrentTenantId);
        modelBuilder.Entity<TestQuestion>()
            .HasQueryFilter(TenantFilter, question => question.TenantId == CurrentTenantId);
        modelBuilder.Entity<EvaluationRun>()
            .HasQueryFilter(TenantFilter, run => run.TenantId == CurrentTenantId);
        modelBuilder.Entity<MemoryNote>()
            .HasQueryFilter(TenantFilter, note => note.TenantId == CurrentTenantId)
            .HasQueryFilter(OwnerFilter, note => note.OwnerId == CurrentUserId);
        modelBuilder.Entity<MemoryProposal>()
            .HasQueryFilter(TenantFilter, proposal => proposal.TenantId == CurrentTenantId)
            .HasQueryFilter(OwnerFilter, proposal => proposal.OwnerId == CurrentUserId);
        modelBuilder.Entity<MemorySettings>()
            .HasQueryFilter(TenantFilter, settings => settings.TenantId == CurrentTenantId)
            .HasQueryFilter(OwnerFilter, settings => settings.OwnerId == CurrentUserId);
    }
}
