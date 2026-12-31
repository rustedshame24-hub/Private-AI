using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="TestQuestion"/> to the <c>test_questions</c> table. It has no foreign key to the message it was made of: it stays
/// when that conversation is deleted.
/// </summary>
internal sealed class TestQuestionConfiguration : IEntityTypeConfiguration<TestQuestion>
{
    public void Configure(EntityTypeBuilder<TestQuestion> builder)
    {
        builder.ToTable("test_questions");

        builder.HasKey(question => question.Id);
        builder.Property(question => question.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(question => question.TenantId).IsTenant();
        builder.HasIndex(question => question.TenantId).HasDatabaseName("ix_test_questions_tenant_id");
        builder.Property(question => question.Question).HasColumnName("question");
        builder.Property(question => question.Before).HasColumnName("question_before");
        builder.Property(question => question.Source)
            .HasColumnName("source")
            .HasConversion(source => source.Value, value => new SourceId(value))
            .HasMaxLength(SourceId.MaxLength);
        builder.Property(question => question.MustBeNotFound).HasColumnName("must_be_not_found");
        builder.PrimitiveCollection(question => question.MustSay).HasColumnName("must_say");
        builder.PrimitiveCollection(question => question.MustNotSay).HasColumnName("must_not_say");
        builder.Property(question => question.CreatedBy)
            .HasColumnName("created_by")
            .HasConversion(id => id.Value, value => new UserId(value))
            .IsRequired();
        builder.Property(question => question.CreatedAt).HasColumnName("created_at");
    }
}
