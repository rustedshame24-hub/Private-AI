using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="HistorySummary"/> to the <c>conversation_summaries</c> table: at most one row per conversation. It is reached
/// through its conversation, whose owner is the only one who sees it.
/// </summary>
internal sealed class HistorySummaryConfiguration : IEntityTypeConfiguration<HistorySummary>
{
    private const int ModelMaxLength = 200;

    public void Configure(EntityTypeBuilder<HistorySummary> builder)
    {
        builder.ToTable("conversation_summaries");

        // One per conversation, and deleted with it.
        builder.HasKey(summary => summary.ConversationId);
        builder.Property(summary => summary.ConversationId).HasColumnName("conversation_id").ValueGeneratedNever();
        builder.HasOne<Conversation>()
            .WithOne(conversation => conversation.Summary)
            .HasForeignKey<HistorySummary>(summary => summary.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(summary => summary.MessageCount).HasColumnName("message_count");
        builder.Property(summary => summary.Facts).HasColumnName("facts").IsRequired();
        builder.Property(summary => summary.Asked)
            .HasColumnName("asked")
            .HasColumnType("jsonb")
            .HasConversion(JsonColumns.AsJson<string>(), JsonColumns.Unchanged<string>());
        builder.Property(summary => summary.Model).HasColumnName("model").HasMaxLength(ModelMaxLength);
        builder.Ignore(summary => summary.IsEmpty);
        builder.Ignore(summary => summary.FactLines);
        builder.Property(summary => summary.WrittenAt).HasColumnName("written_at");
    }
}
