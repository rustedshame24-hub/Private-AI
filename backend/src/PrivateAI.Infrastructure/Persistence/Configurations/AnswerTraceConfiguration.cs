using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Diagnostics;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="AnswerTrace"/> to the <c>answer_traces</c> table: one row per question. It is reached through its question, and
/// so through the conversation, whose owner is the only one who sees it.
/// </summary>
internal sealed class AnswerTraceConfiguration : IEntityTypeConfiguration<AnswerTrace>
{
    private const int CodeMaxLength = 100;
    private const int ModelMaxLength = 200;
    private const int VersionMaxLength = 100;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public void Configure(EntityTypeBuilder<AnswerTrace> builder)
    {
        builder.ToTable("answer_traces");

        // One per question. Deleted with it, and so with the conversation; the same for the reply.
        builder.HasKey(trace => trace.QuestionId);
        builder.Property(trace => trace.QuestionId).HasColumnName("question_id").ValueGeneratedNever();
        builder.HasOne<Message>().WithOne(message => message.Trace).HasForeignKey<AnswerTrace>(trace => trace.QuestionId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(trace => trace.ReplyId).HasColumnName("reply_id");
        builder.HasOne<Message>().WithMany().HasForeignKey(trace => trace.ReplyId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(trace => trace.ReplyId).IsUnique().HasDatabaseName("ux_answer_traces_reply_id");

        builder.Property(trace => trace.TraceId).HasColumnName("trace_id").HasMaxLength(CurrentTrace.IdLength);
        builder.HasIndex(trace => trace.TraceId).HasDatabaseName("ix_answer_traces_trace_id");
        builder.Property(trace => trace.StartedAt).HasColumnName("started_at");
        builder.Property(trace => trace.Duration).HasColumnName("duration");

        // Enums by name, readable in psql, and safe when an enum is put in another order.
        builder.Property(trace => trace.Outcome).HasColumnName("outcome").HasConversion<string>().HasMaxLength(CodeMaxLength);
        builder.Property(trace => trace.Failure).HasColumnName("failure").HasMaxLength(CodeMaxLength);
        builder.Property(trace => trace.Problems)
            .HasColumnName("problems")
            .HasColumnType("text[]")
            .HasConversion(
                new ValueConverter<IReadOnlyList<AnswerProblem>, string[]>(
                    problems => problems.Select(problem => problem.ToString()).ToArray(),
                    names => names.Select(name => Enum.Parse<AnswerProblem>(name)).ToList()),
                Unchanged<AnswerProblem>());
        builder.Property(trace => trace.Kind).HasColumnName("message_kind").HasConversion<string>().HasMaxLength(CodeMaxLength);
        builder.Property(trace => trace.Source)
            .HasColumnName("source")
            .HasConversion(source => source!.Value, value => new SourceId(value))
            .HasMaxLength(SourceId.MaxLength);
        builder.Property(trace => trace.ChosenBy).HasColumnName("chosen_by").HasConversion<string>().HasMaxLength(CodeMaxLength);
        builder.Property(trace => trace.HintFailure).HasColumnName("hint_failure").HasMaxLength(CodeMaxLength);
        builder.Property(trace => trace.Model).HasColumnName("model").HasMaxLength(ModelMaxLength);
        builder.Property(trace => trace.Temperature).HasColumnName("temperature");
        builder.ComplexProperty(trace => trace.Versions, versions =>
        {
            versions.Property(value => value.Prompts).HasColumnName("prompt_version").HasMaxLength(VersionMaxLength);
            versions.Property(value => value.Configuration).HasColumnName("configuration_version").HasMaxLength(VersionMaxLength);
            versions.Property(value => value.Fingerprint).HasColumnName("configuration_fingerprint").HasMaxLength(VersionMaxLength);
            versions.Property(value => value.Build).HasColumnName("build").HasMaxLength(VersionMaxLength);
        });

        builder.Property(trace => trace.Steps)
            .HasColumnName("steps")
            .HasColumnType("jsonb")
            .HasConversion(AsJson<AnswerStep>(), Unchanged<AnswerStep>());

        // May repeat what the user wrote: as private as the question.
        builder.Property(trace => trace.RefusedRewrites)
            .HasColumnName("refused_rewrites")
            .HasColumnType("jsonb")
            .HasConversion(AsJson<RefusedRewrite>(), Unchanged<RefusedRewrite>());
    }

    private static ValueConverter<IReadOnlyList<T>, string> AsJson<T>() => new(
        items => JsonSerializer.Serialize(items, Json),
        json => JsonSerializer.Deserialize<List<T>>(json, Json)!);

    /// <summary>A trace never changes after it is saved, so its lists are only compared by what is in them.</summary>
    private static ValueComparer<IReadOnlyList<T>> Unchanged<T>() => new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        items => items.Count,
        items => items.ToList());
}
