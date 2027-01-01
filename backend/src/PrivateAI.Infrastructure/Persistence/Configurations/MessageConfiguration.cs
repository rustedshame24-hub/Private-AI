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

/// <summary>Maps <see cref="Message"/> to the <c>messages</c> table.</summary>
internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    private const int RoleMaxLength = 16;
    private const int ModelMaxLength = 200;
    private const int RatingMaxLength = 32;

    // Enums by name ("pie", not 0), so reordering an enum can never change what an old row means.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly ValueConverter<IReadOnlyList<MessageSource>?, string?> SourcesConverter = new(
        sources => sources == null ? null : JsonSerializer.Serialize(sources, Json),
        json => json == null ? null : JsonSerializer.Deserialize<List<MessageSource>>(json, Json));

    // Sources never change after the reply is saved; comparing them as a sequence keeps EF from rewriting them.
    private static readonly ValueComparer<IReadOnlyList<MessageSource>?> SourcesComparer = new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        sources => sources == null ? 0 : sources.Count,
        sources => sources == null ? null : sources.ToList());

    private static readonly ValueConverter<IReadOnlyList<MessageToolCall>?, string?> ToolCallsConverter = new(
        toolCalls => toolCalls == null ? null : JsonSerializer.Serialize(toolCalls, Json),
        json => json == null ? null : JsonSerializer.Deserialize<List<MessageToolCall>>(json, Json));

    private static readonly ValueComparer<IReadOnlyList<MessageToolCall>?> ToolCallsComparer = new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        toolCalls => toolCalls == null ? 0 : toolCalls.Count,
        toolCalls => toolCalls == null ? null : toolCalls.ToList());

    private static readonly ValueConverter<IReadOnlyList<MessageChoice>?, string?> ChoicesConverter = new(
        choices => choices == null ? null : JsonSerializer.Serialize(choices, Json),
        json => json == null ? null : JsonSerializer.Deserialize<List<MessageChoice>>(json, Json));

    private static readonly ValueComparer<IReadOnlyList<MessageChoice>?> ChoicesComparer = new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        choices => choices == null ? 0 : choices.Count,
        choices => choices == null ? null : choices.ToList());

    private static readonly ValueConverter<IReadOnlyList<EarlierConversation>?, string?> EarlierConversationsConverter = new(
        conversations => conversations == null ? null : JsonSerializer.Serialize(conversations, Json),
        json => json == null ? null : JsonSerializer.Deserialize<List<EarlierConversation>>(json, Json));

    private static readonly ValueComparer<IReadOnlyList<EarlierConversation>?> EarlierConversationsComparer = new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        conversations => conversations == null ? 0 : conversations.Count,
        conversations => conversations == null ? null : conversations.ToList());

    private static readonly ValueConverter<NotesOfReply?, string?> NotesConverter = new(
        notes => notes == null ? null : JsonSerializer.Serialize(notes, Json),
        json => json == null ? null : JsonSerializer.Deserialize<NotesOfReply>(json, Json));

    private static readonly ValueConverter<MessageCheck?, string?> CheckConverter = new(
        check => check == null ? null : JsonSerializer.Serialize(check, Json),
        json => json == null ? null : JsonSerializer.Deserialize<MessageCheck>(json, Json));

    private static readonly ValueComparer<MessageCheck?> CheckComparer = new(
        (left, right) => ReferenceEquals(left, right)
            || (left != null && right != null && left.Numbers.SequenceEqual(right.Numbers) && left.Citations.SequenceEqual(right.Citations)),
        check => check == null ? 0 : check.Numbers.Count + check.Citations.Count,
        check => check);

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

        // What a user message was answered as when its own words do not say it all. NULL when it was answered as typed, for
        // replies, and for messages saved before it existed. As private as the message, and deleted with it.
        builder.Property(message => message.StandaloneQuestion).HasColumnName("standalone_question");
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

        // Tools the model used for a reply (name, arguments, outcome), as one JSON array. NULL (no tools
        // offered) and [] (offered, not used) stay different. Tool results are not stored: they may hold personal data.
        builder.Property(message => message.ToolCalls)
            .HasColumnName("tool_calls")
            .HasColumnType("jsonb")
            .HasConversion(ToolCallsConverter, ToolCallsComparer);

        // Where a reply's answer came from: the source's id, "documents" or a connector's such as "gudang". NULL for
        // user messages and replies saved before it existed.
        builder.Property(message => message.AnswerSource)
            .HasColumnName("answer_source")
            .HasConversion(source => source!.Value, value => new SourceId(value))
            .HasMaxLength(SourceId.MaxLength);

        // The id a reply's work was logged with, to search the log for an answer that went wrong. NULL for user messages
        // and replies saved before it existed.
        builder.Property(message => message.TraceId).HasColumnName("trace_id").HasMaxLength(CurrentTrace.IdLength);

        // The questions a reply asks the user to choose from (letter, question), as one JSON array. NULL for every other
        // message. They hold what the user asked, so they are as private as the message, and deleted with it.
        builder.Property(message => message.Choices)
            .HasColumnName("choices")
            .HasColumnType("jsonb")
            .HasConversion(ChoicesConverter, ChoicesComparer);

        // What code found in a reply that is not in its passages (numbers, citations), as one JSON object. NULL when there was
        // nothing to hold it against, and for replies saved before it existed; empty lists mean checked and fine.
        builder.Property(message => message.Check)
            .HasColumnName("answer_check")
            .HasColumnType("jsonb")
            .HasConversion(CheckConverter, CheckComparer);

        // Earlier conversations a reply refers to (number, id, title, day), as one JSON array. NULL for every other message; []
        // means searched, none found. No foreign key: the reference stays when that conversation is deleted.
        builder.Property(message => message.EarlierConversations)
            .HasColumnName("earlier_conversations")
            .HasColumnType("jsonb")
            .HasConversion(EarlierConversationsConverter, EarlierConversationsComparer);

        // The notes a reply has to do with, by their ids, as one JSON object. NULL for every message without one. No foreign key: the id
        // of a note that is deleted stays, and says nothing.
        builder.Property(message => message.Notes)
            .HasColumnName("notes")
            .HasColumnType("jsonb")
            .HasConversion(NotesConverter);

        // What the user thinks of a reply: columns of the message row, all NULL until they say. The correction holds their own
        // words, so it is as private as the message, and deleted with it.
        builder.ComplexProperty(message => message.Rating, rating =>
        {
            rating.Property(value => value.Verdict).HasColumnName("rating").HasConversion<string>().HasMaxLength(RatingMaxLength);
            rating.Property(value => value.Reason).HasColumnName("rating_reason").HasConversion<string>().HasMaxLength(RatingMaxLength);
            rating.Property(value => value.Correction).HasColumnName("rating_correction").HasMaxLength(MessageRating.MaxCorrectionLength);
            rating.Property(value => value.RatedAt).HasColumnName("rated_at");
        });

        // One message per position in a conversation. If two requests append at the same moment,
        // the database rejects the second one instead of mixing their messages.
        builder.HasIndex(message => new { message.ConversationId, message.Sequence })
            .IsUnique()
            .HasDatabaseName("ux_messages_conversation_sequence");
    }
}
