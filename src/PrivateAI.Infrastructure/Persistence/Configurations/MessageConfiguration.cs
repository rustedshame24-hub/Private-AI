using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Message"/> to the <c>messages</c> table.</summary>
internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    private const int RoleMaxLength = 16;
    private const int ModelMaxLength = 200;

    private static readonly JsonSerializerOptions SourcesJson = new(JsonSerializerDefaults.Web);

    private static readonly ValueConverter<IReadOnlyList<MessageSource>?, string?> SourcesConverter = new(
        sources => sources == null ? null : JsonSerializer.Serialize(sources, SourcesJson),
        json => json == null ? null : JsonSerializer.Deserialize<List<MessageSource>>(json, SourcesJson));

    // Sources never change after the reply is saved; comparing them as a sequence keeps EF from rewriting them.
    private static readonly ValueComparer<IReadOnlyList<MessageSource>?> SourcesComparer = new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        sources => sources == null ? 0 : sources.Count,
        sources => sources == null ? null : sources.ToList());

    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("messages");

        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id)
            .HasColumnName("id")
            .ValueGeneratedNever(); // Without this, EF would treat new messages (id already set) as existing rows.
        builder.Property(message => message.ConversationId).HasColumnName("conversation_id");
        builder.Property(message => message.Sequence).HasColumnName("sequence");
        builder.Property(message => message.Role)
            .HasColumnName("role")
            .HasConversion<string>() // Stored as "User" / "Assistant": readable in psql.
            .HasMaxLength(RoleMaxLength);
        builder.Property(message => message.Content).HasColumnName("content").IsRequired();
        builder.Property(message => message.Model).HasColumnName("model").HasMaxLength(ModelMaxLength);
        builder.Property(message => message.CreatedAt).HasColumnName("created_at");

        // GenerationStats is a value object: stored as columns of the message row, all NULL for user messages.
        builder.ComplexProperty(message => message.Stats, stats =>
        {
            stats.Property(value => value.PromptTokens).HasColumnName("prompt_tokens");
            stats.Property(value => value.CompletionTokens).HasColumnName("completion_tokens");
            stats.Property(value => value.Duration).HasColumnName("generation_duration");
        });

        // Knowledge base passages behind a reply, as one JSON array; only ever read with the message.
        // NULL (knowledge base not used) and [] (searched, nothing found) stay different.
        builder.Property(message => message.Sources)
            .HasColumnName("sources")
            .HasColumnType("jsonb")
            .HasConversion(SourcesConverter, SourcesComparer);

        // One message per position in a conversation. If two requests append at the same moment,
        // the database rejects the second one instead of mixing their messages.
        builder.HasIndex(message => new { message.ConversationId, message.Sequence })
            .IsUnique()
            .HasDatabaseName("ux_messages_conversation_sequence");
    }
}
