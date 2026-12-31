using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="EvaluationRun"/> to <c>evaluation_runs</c> and its answers to <c>evaluation_results</c>. An answer is deleted with
/// its run and with its test question, so nothing of a deleted question is left behind.
/// </summary>
internal sealed class EvaluationRunConfiguration : IEntityTypeConfiguration<EvaluationRun>, IEntityTypeConfiguration<EvaluationResult>
{
    private const int ModelMaxLength = 200;
    private const int VersionMaxLength = 100;

    public void Configure(EntityTypeBuilder<EvaluationRun> builder)
    {
        builder.ToTable("evaluation_runs");

        builder.HasKey(run => run.Id);
        builder.Property(run => run.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(run => run.Number).HasColumnName("number").UseIdentityAlwaysColumn();
        builder.HasIndex(run => run.Number).IsUnique().HasDatabaseName("ux_evaluation_runs_number");
        builder.Property(run => run.TenantId).IsTenant();
        builder.Property(run => run.StartedAt).HasColumnName("started_at");
        builder.Property(run => run.Duration).HasColumnName("duration");
        builder.Property(run => run.Rounds).HasColumnName("rounds");
        builder.Property(run => run.Model).HasColumnName("model").HasMaxLength(ModelMaxLength);
        builder.Property(run => run.Temperature).HasColumnName("temperature");
        builder.ComplexProperty(run => run.Versions, versions =>
        {
            versions.Property(value => value.Prompts).HasColumnName("prompt_version").HasMaxLength(VersionMaxLength);
            versions.Property(value => value.Configuration).HasColumnName("configuration_version").HasMaxLength(VersionMaxLength);
            versions.Property(value => value.Fingerprint).HasColumnName("configuration_fingerprint").HasMaxLength(VersionMaxLength);
            versions.Property(value => value.Build).HasColumnName("build").HasMaxLength(VersionMaxLength);
        });
        builder.HasMany(run => run.Results).WithOne().HasForeignKey(result => result.RunId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(run => run.Results).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(run => run.HasAnswers);
    }

    public void Configure(EntityTypeBuilder<EvaluationResult> builder)
    {
        builder.ToTable("evaluation_results");

        builder.HasKey(result => new { result.RunId, result.TestQuestionId, result.Round });
        builder.Property(result => result.RunId).HasColumnName("run_id");
        builder.Property(result => result.TestQuestionId).HasColumnName("test_question_id");
        builder.HasOne<TestQuestion>().WithMany().HasForeignKey(result => result.TestQuestionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(result => result.TestQuestionId).HasDatabaseName("ix_evaluation_results_test_question_id");
        builder.Property(result => result.Round).HasColumnName("round").ValueGeneratedNever();
        builder.Property(result => result.Answer).HasColumnName("answer");
        builder.Property(result => result.Source).HasColumnName("source").HasMaxLength(SourceId.MaxLength);
        // Also a column of its own: scores are counted in the database.
        builder.Property(result => result.IsRight).HasColumnName("is_right");
        builder.Property(result => result.Mistakes)
            .HasColumnName("mistakes")
            .HasColumnType("jsonb")
            .HasConversion(JsonColumns.AsJson<Mistake>(), JsonColumns.Unchanged<Mistake>());
        builder.Property(result => result.Duration).HasColumnName("duration");
    }
}
