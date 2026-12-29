using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using Qdrant.Client.Grpc;

namespace PrivateAI.RAG.Qdrant;

/// <summary>A chunk as Qdrant stores it: its vector, and a payload with everything needed to cite it.</summary>
internal static class QdrantChunk
{
    public const string DocumentIdField = "document_id";

    private const string ChunkIndexField = "chunk_index";
    private const string PageNumberField = "page_number";
    private const string TextField = "text";

    public static PointStruct ToPoint(KnowledgeChunk chunk)
    {
        var point = new PointStruct
        {
            Id = QdrantPointId.For(chunk.DocumentId, chunk.Index),
            Vectors = chunk.Vector.ToArray(),
            Payload =
            {
                [DocumentIdField] = chunk.DocumentId.ToString(),
                [ChunkIndexField] = chunk.Index,
                [TextField] = chunk.Text,
            },
        };

        if (chunk.PageNumber is { } page)
        {
            point.Payload[PageNumberField] = page;
        }

        return point;
    }

    /// <exception cref="KnowledgeIndexException">The point does not have the fields of a chunk.</exception>
    public static KnowledgeIndexHit ToHit(ScoredPoint point)
    {
        var payload = point.Payload;
        if (!payload.TryGetValue(DocumentIdField, out var documentId) || !Guid.TryParse(documentId.StringValue, out var id)
            || !payload.TryGetValue(ChunkIndexField, out var chunkIndex)
            || !payload.TryGetValue(TextField, out var text))
        {
            throw new KnowledgeIndexException($"Qdrant returned point {point.Id} without the expected chunk fields.");
        }

        int? pageNumber = payload.TryGetValue(PageNumberField, out var page) ? (int)page.IntegerValue : null;
        return new KnowledgeIndexHit(id, (int)chunkIndex.IntegerValue, pageNumber, text.StringValue, point.Score);
    }
}
