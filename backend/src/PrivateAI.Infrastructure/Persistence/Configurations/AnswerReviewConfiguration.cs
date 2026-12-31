using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.Chat.Domain;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="AnswerReview"/> to the <c>answer_reviews</c> table: at most one row per question. The foreign key deletes it
/// with the question; the two modules know nothing of it, only this project knows both.
/// </summary>
internal sealed class AnswerReviewConfiguration : IEntityTypeConfiguration<AnswerReview>
{
    private const int DecisionMaxLength = 32;

    public void Configure(EntityTypeBuilder<AnswerReview> builder)
    {
        builder.ToTable("answer_reviews");

        builder.HasKey(review => review.QuestionId);
        builder.Property(review => review.QuestionId).HasColumnName("question_id").ValueGeneratedNever();
        builder.HasOne<Message>().WithOne().HasForeignKey<AnswerReview>(review => review.QuestionId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(review => review.TenantId).IsTenant();
        builder.Property(review => review.Decision).HasColumnName("decision").HasConversion<string>().HasMaxLength(DecisionMaxLength);
        builder.Property(review => review.DecidedBy)
            .HasColumnName("decided_by")
            .HasConversion(id => id.Value, value => new UserId(value))
            .IsRequired();
        builder.Property(review => review.DecidedAt).HasColumnName("decided_at");
    }
}
