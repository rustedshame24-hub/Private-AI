using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="MemoryNote"/> to the <c>memories</c> table. The foreign key deletes a note with the conversation it was said in;
/// the two modules know nothing of it, only this project knows both.
/// </summary>
internal sealed class MemoryNoteConfiguration : IEntityTypeConfiguration<MemoryNote>
{
    private const int KindMaxLength = 32;
    private const int RecipeMaxLength = 200;

    /// <summary>A vector is replaced, never changed, so the same one is the same list.</summary>
    private static readonly ValueComparer<IReadOnlyList<float>?> SameVector = new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        vector => vector == null ? 0 : vector.Count,
        vector => vector);

    public void Configure(EntityTypeBuilder<MemoryNote> builder)
    {
        builder.ToTable("memories");

        builder.HasKey(note => note.Id);
        builder.Property(note => note.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(note => note.OwnerId).IsOwner();
        builder.Property(note => note.TenantId).IsTenant();
        builder.HasIndex(note => new { note.TenantId, note.OwnerId }).HasDatabaseName("ix_memories_tenant_id_owner_id");
        builder.Property(note => note.Text).HasColumnName("text").HasMaxLength(MemoryNote.MaxTextLength);
        builder.Property(note => note.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(KindMaxLength);
        builder.Property(note => note.ValidUntil).HasColumnName("valid_until");
        builder.Property(note => note.ConversationId).HasColumnName("conversation_id");
        builder.HasOne<Conversation>().WithMany().HasForeignKey(note => note.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(note => note.ConversationId).HasDatabaseName("ix_memories_conversation_id");
        builder.Property(note => note.CreatedAt).HasColumnName("created_at");
        builder.Property(note => note.ChangedAt).HasColumnName("changed_at");

        builder.Property(note => note.Vector)
            .HasColumnName("vector")
            .HasColumnType("real[]")
            .HasConversion(vector => vector == null ? null : vector.ToArray(), values => values, SameVector);
        builder.Property(note => note.VectorRecipe).HasColumnName("vector_recipe").HasMaxLength(RecipeMaxLength);
    }
}
