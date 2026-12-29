using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="KnowledgeDocument"/> to the <c>knowledge_documents</c> table.</summary>
internal sealed class KnowledgeDocumentConfiguration : IEntityTypeConfiguration<KnowledgeDocument>
{
    public const string ContentHashIndexName = "ux_knowledge_documents_tenant_content_hash";
    public const string ReplacesIndexName = "ux_knowledge_documents_replaces_id";

    private const int EnumMaxLength = 16;
    private const int Sha256HexLength = 64;

    private static readonly JsonSerializerOptions SectionsJson = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<KnowledgeDocument> builder)
    {
        builder.ToTable("knowledge_documents");

        builder.HasKey(document => document.Id);
        builder.Property(document => document.Id)
            .HasColumnName("id")
            .ValueGeneratedNever(); // The domain creates ids (GUID v7); the database never does.
        builder.Property(document => document.OwnerId).IsOwner();
        builder.Property(document => document.TenantId).IsTenant();
        builder.Property(document => document.FileName)
            .HasColumnName("file_name")
            .HasMaxLength(KnowledgeDocument.MaxFileNameLength)
            .IsRequired();
        builder.Property(document => document.Kind)
            .HasColumnName("kind")
            .HasConversion<string>() // "Pdf", "Markdown", ...: readable in psql.
            .HasMaxLength(EnumMaxLength);
        builder.Property(document => document.SizeBytes).HasColumnName("size_bytes");
        builder.Property(document => document.ContentHash)
            .HasColumnName("content_hash")
            .HasMaxLength(Sha256HexLength)
            .IsFixedLength()
            .IsRequired();
        builder.Property(document => document.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(EnumMaxLength)
            // Only saved when nobody changed it meanwhile: indexing that ends must not bring back a document deleted during it.
            .IsConcurrencyToken();
        builder.Property(document => document.FailureReason)
            .HasColumnName("failure_reason")
            .HasMaxLength(KnowledgeDocument.MaxFailureReasonLength);
        builder.Property(document => document.ChunkCount).HasColumnName("chunk_count");
        builder.Property(document => document.UploadedAt).HasColumnName("uploaded_at");
        builder.Property(document => document.ProcessedAt).HasColumnName("processed_at");
        builder.Property(document => document.Version)
            .HasColumnName("version")
            .HasDefaultValue(KnowledgeDocument.FirstVersion) // for the documents uploaded before there were versions
            .ValueGeneratedNever();
        // Not a foreign key: the older version may be deleted at any moment, and the number of this one stays what it is.
        builder.Property(document => document.ReplacesId).HasColumnName("replaces_id");

        // The extracted text: one JSON array of {pageNumber, text}. It is only ever read and written
        // whole, never queried, so a jsonb column keeps it simple. List queries never select it.
        builder.Property(document => document.Sections)
            .HasColumnName("sections")
            .HasColumnType("jsonb")
            .HasConversion(SectionsConverter, SectionsComparer)
            .IsRequired();

        // The same file uploaded twice: the database has the final word, even for two uploads at once. Per tenant:
        // being refused a file must not tell that another organisation has it. One that is being deleted does not count.
        builder.HasIndex(document => new { document.TenantId, document.ContentHash })
            .IsUnique()
            .HasFilter("status <> 'Deleting'")
            .HasDatabaseName(ContentHashIndexName);

        // One newer version at a time. One that failed or is being deleted does not count: the user may try again.
        builder.HasIndex(document => document.ReplacesId)
            .IsUnique()
            .HasFilter("status NOT IN ('Failed', 'Deleting')")
            .HasDatabaseName(ReplacesIndexName);

        // The document list: one tenant's documents, sorted by upload time.
        builder.HasIndex(document => new { document.TenantId, document.UploadedAt })
            .HasDatabaseName("ix_knowledge_documents_tenant_uploaded_at");
    }

    private static readonly ValueConverter<IReadOnlyList<DocumentSection>, string> SectionsConverter = new(
        sections => JsonSerializer.Serialize(sections, SectionsJson),
        json => JsonSerializer.Deserialize<List<DocumentSection>>(json, SectionsJson) ?? new List<DocumentSection>());

    // Sections never change after upload; comparing them as a sequence keeps EF from rewriting the text.
    private static readonly ValueComparer<IReadOnlyList<DocumentSection>> SectionsComparer = new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        sections => sections.Count,
        sections => sections.ToList());
}
