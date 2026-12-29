using Microsoft.EntityFrameworkCore;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// EF Core session for the application's tables: chat history and knowledge documents.
/// One instance per HTTP request (scoped).
/// </summary>
/// <remarks>
/// Every query only sees the current user's data: a conversation is its owner's, a document is its tenant's
/// (ADR-0024). A document that is being deleted is hidden from everyone. The filters are here, not in the repositories, so that
/// a query written later cannot forget them.
/// They also apply to ExecuteDelete and ExecuteUpdate. Skipping one takes IgnoreQueryFilters with its name.
/// </remarks>
public sealed class ChatDbContext(DbContextOptions<ChatDbContext> options, ICurrentUser user) : DbContext(options)
{
    internal const string OwnerFilter = "Owner";
    internal const string TenantFilter = "Tenant";
    internal const string DeletingFilter = "Deleting";

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();

    // Read by the filters at every query. EF Core builds the model once and then puts the querying context in their place.
    private UserId CurrentUserId => user.UserId;

    private TenantId CurrentTenantId => user.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // Picks up every IEntityTypeConfiguration in this assembly (conversations, messages, knowledge documents).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChatDbContext).Assembly);

        modelBuilder.Entity<Conversation>()
            .HasQueryFilter(TenantFilter, conversation => conversation.TenantId == CurrentTenantId)
            .HasQueryFilter(OwnerFilter, conversation => conversation.OwnerId == CurrentUserId);
        modelBuilder.Entity<KnowledgeDocument>()
            .HasQueryFilter(TenantFilter, document => document.TenantId == CurrentTenantId)
            .HasQueryFilter(DeletingFilter, document => document.Status != DocumentStatus.Deleting);
    }
}
