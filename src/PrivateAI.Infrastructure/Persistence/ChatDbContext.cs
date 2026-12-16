using Microsoft.EntityFrameworkCore;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>EF Core session for the chat history tables. One instance per HTTP request (scoped).</summary>
public sealed class ChatDbContext(DbContextOptions<ChatDbContext> options) : DbContext(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // Picks up ConversationConfiguration and MessageConfiguration from this assembly.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChatDbContext).Assembly);
    }
}
