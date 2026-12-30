using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using Qdrant.Client.Grpc;

namespace PrivateAI.RAG.Qdrant;

/// <summary>A chunk as Qdrant stores it: its vector, and a payload with everything needed to cite it.</summary>
internal static class QdrantChunk
{
    public const string TenantIdField = "tenant_id";
    public const string DocumentIdField = "document_id";
    public const string CodesField = "codes";

    private const string OwnerIdField = "owner_id";
    private const string ChunkIndexField = "chunk_index";
    private const string PageNumberField = "page_number";
    private const string HeadingField = "heading";
    private const string SeparatorField = "separator";
    private const string TextField = "text";

    public static PointStruct ToPoint(KnowledgeChunk chunk)
    {
        var content = chunk.Content;
        var point = new PointStruct
        {
            Id = QdrantPointId.For(chunk.DocumentId, content.Index),
            Vectors = chunk.Vector.ToArray(),
            Payload =
            {
                [TenantIdField] = chunk.TenantId.Value.ToString(),
                [OwnerIdField] = chunk.OwnerId.Value.ToString(),
                [DocumentIdField] = chunk.DocumentId.ToString(),
                [ChunkIndexField] = content.Index,
                [SeparatorField] = content.Separator,
                [TextField] = content.Text,
            },
        };

        if (content.PageNumber is { } page)
        {
            point.Payload[PageNumberField] = page;
        }

        if (chunk.Codes.Count > 0)
        {
            point.Payload[CodesField] = chunk.Codes.ToArray();
        }

        if (content.Heading is { } heading)
        {
            point.Payload[HeadingField] = heading;
        }

        return point;
    }

    /// <exception cref="KnowledgeIndexException">The point does not have the fields of a chunk.</exception>
    public static (Guid DocumentId, TextChunk Content) Read(PointId point, IReadOnlyDictionary<string, Value> payload)
    {
        if (!payload.TryGetValue(DocumentIdField, out var documentId) || !Guid.TryParse(documentId.StringValue, out var id)
            || !payload.TryGetValue(ChunkIndexField, out var index)
            || !payload.TryGetValue(SeparatorField, out var separator)
            || !payload.TryGetValue(TextField, out var text))
        {
            throw new KnowledgeIndexException($"Qdrant returned point {point} without the expected chunk fields.");
        }

        return (id, new TextChunk(
            (int)index.IntegerValue,
            payload.TryGetValue(PageNumberField, out var page) ? (int)page.IntegerValue : null,
            payload.TryGetValue(HeadingField, out var heading) ? heading.StringValue : null,
            separator.StringValue,
            text.StringValue));
    }
}
