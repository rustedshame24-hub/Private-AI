using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Conversation"/> to the <c>conversations</c> table.</summary>
internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("conversations");

        builder.HasKey(conversation => conversation.Id);
        builder.Property(conversation => conversation.Id)
            .HasColumnName("id")
            .ValueGeneratedNever(); // The domain creates ids (GUID v7); the database never does.
        builder.Property(conversation => conversation.Title)
            .HasColumnName("title")
            .HasMaxLength(Conversation.MaxTitleLength)
            .IsRequired();
        builder.Property(conversation => conversation.CreatedAt).HasColumnName("created_at");
        builder.Property(conversation => conversation.UpdatedAt).HasColumnName("updated_at");

        // The conversation list is sorted by latest activity.
        builder.HasIndex(conversation => conversation.UpdatedAt).HasDatabaseName("ix_conversations_updated_at");

        builder.HasMany(conversation => conversation.Messages)
            .WithOne()
            .HasForeignKey(message => message.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Messages is a read-only view; EF reads and writes the private _messages list behind it.
        builder.Navigation(conversation => conversation.Messages).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
