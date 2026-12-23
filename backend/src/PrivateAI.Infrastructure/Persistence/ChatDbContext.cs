using Microsoft.EntityFrameworkCore;
using PrivateAI.Domain.Conversations;
using PrivateAI.Domain.Knowledge;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// EF Core session for the application's tables: chat history and knowledge documents.
/// One instance per HTTP request (scoped).
/// </summary>
public sealed class ChatDbContext(DbContextOptions<ChatDbContext> options) : DbContext(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // Picks up every IEntityTypeConfiguration in this assembly (conversations, messages, knowledge documents).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChatDbContext).Assembly);
    }
}
