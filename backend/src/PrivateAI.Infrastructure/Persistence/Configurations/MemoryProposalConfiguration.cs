using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="MemoryProposal"/> to the <c>memory_proposals</c> table. It goes with its conversation, as the notes do.</summary>
internal sealed class MemoryProposalConfiguration : IEntityTypeConfiguration<MemoryProposal>
{
    private const int NameMaxLength = 32;
    private const int RecipeMaxLength = 200;

    public void Configure(EntityTypeBuilder<MemoryProposal> builder)
    {
        builder.ToTable("memory_proposals");

        builder.HasKey(proposal => proposal.Id);
        builder.Property(proposal => proposal.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(proposal => proposal.OwnerId).IsOwner();
        builder.Property(proposal => proposal.TenantId).IsTenant();
        builder.HasIndex(proposal => new { proposal.TenantId, proposal.OwnerId }).HasDatabaseName("ix_memory_proposals_tenant_id_owner_id");
        builder.Property(proposal => proposal.ConversationId).HasColumnName("conversation_id");
        builder.HasOne<Conversation>().WithMany().HasForeignKey(proposal => proposal.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(proposal => proposal.ConversationId).HasDatabaseName("ix_memory_proposals_conversation_id");
        builder.Property(proposal => proposal.ReplyId).HasColumnName("reply_id");
        builder.HasIndex(proposal => proposal.ReplyId).IsUnique().HasDatabaseName("ix_memory_proposals_reply_id");
        builder.Property(proposal => proposal.Text).HasColumnName("text").HasMaxLength(MemoryNote.MaxTextLength);
        builder.Property(proposal => proposal.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(NameMaxLength);
        builder.Property(proposal => proposal.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(NameMaxLength);
        builder.Property(proposal => proposal.Vector).IsVector();
        builder.Property(proposal => proposal.VectorRecipe).HasColumnName("vector_recipe").HasMaxLength(RecipeMaxLength);
        builder.Property(proposal => proposal.CreatedAt).HasColumnName("created_at");
        builder.Property(proposal => proposal.DecidedAt).HasColumnName("decided_at");
    }
}
