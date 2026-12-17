using System.Globalization;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using PrivateAI.Application.Knowledge;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using static Qdrant.Client.Grpc.Conditions;

namespace PrivateAI.RAG.Qdrant;

/// <summary>
/// <see cref="IKnowledgeIndex"/> on Qdrant. One collection holds every chunk: its vector plus a payload
/// with the document id, position, page and text. The collection is created on first use.
/// </summary>
internal sealed partial class QdrantKnowledgeIndex(
    QdrantClient client, QdrantOptions options, ILogger<QdrantKnowledgeIndex> logger) : IKnowledgeIndex, IDisposable
{
    private const string DocumentIdField = "document_id";
    private const string ChunkIndexField = "chunk_index";
    private const string PageNumberField = "page_number";
    private const string TextField = "text";

    private readonly SemaphoreSlim _collectionLock = new(1, 1);
    private volatile bool _collectionReady;

    public async Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        if (chunks.Count == 0)
        {
            return;
        }

        foreach (var chunk in chunks)
        {
            EnsureVectorSize(chunk.Vector);
        }

        await EnsureCollectionAsync(cancellationToken);
        await CallAsync(
            () => client.UpsertAsync(options.CollectionName, [.. chunks.Select(ToPoint)], wait: true, cancellationToken: cancellationToken),
            "store chunks",
            cancellationToken);
    }

    public async Task DeleteDocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        await EnsureCollectionAsync(cancellationToken);
        await CallAsync(
            () => client.DeleteAsync(
                options.CollectionName,
                MatchKeyword(DocumentIdField, documentId.ToString()),
                wait: true,
                cancellationToken: cancellationToken),
            "delete a document's chunks",
            cancellationToken);
    }

    public async Task<IReadOnlyList<KnowledgeIndexHit>> SearchAsync(
        ReadOnlyMemory<float> queryVector, int limit, double minScore, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        EnsureVectorSize(queryVector);

        await EnsureCollectionAsync(cancellationToken);
        var points = await CallAsync(
            () => client.QueryAsync(
                options.CollectionName,
                query: queryVector.ToArray(),
                scoreThreshold: (float)minScore,
                limit: (ulong)limit,
                payloadSelector: true,
                cancellationToken: cancellationToken),
            "search",
            cancellationToken);
        return [.. points.Select(ToHit)];
    }

    public void Dispose() => _collectionLock.Dispose();

    private async Task EnsureCollectionAsync(CancellationToken cancellationToken)
    {
        if (_collectionReady)
        {
            return;
        }

        await _collectionLock.WaitAsync(cancellationToken);
        try
        {
            if (!_collectionReady)
            {
                await CallAsync(() => CreateOrCheckCollectionAsync(cancellationToken), "prepare the collection", cancellationToken);
                _collectionReady = true;
            }
        }
        finally
        {
            _collectionLock.Release();
        }
    }

    private async Task<bool> CreateOrCheckCollectionAsync(CancellationToken cancellationToken)
    {
        var name = options.CollectionName;
        if (!await client.CollectionExistsAsync(name, cancellationToken))
        {
            await client.CreateCollectionAsync(
                name,
                new VectorParams { Size = (ulong)options.VectorSize, Distance = Distance.Cosine },
                cancellationToken: cancellationToken);

            // Deleting a document filters on document_id; the index keeps that fast as chunks pile up.
            await client.CreatePayloadIndexAsync(name, DocumentIdField, PayloadSchemaType.Keyword, cancellationToken: cancellationToken);
            LogCollectionCreated(logger, name, options.VectorSize);
            return true;
        }

        var info = await client.GetCollectionInfoAsync(name, cancellationToken);
        var size = info.Config.Params.VectorsConfig.Params.Size;
        if (size != (ulong)options.VectorSize)
        {
            throw new KnowledgeIndexException(string.Create(
                CultureInfo.InvariantCulture,
                $"Qdrant collection '{name}' stores vectors of {size} numbers, but the embedding model makes {options.VectorSize}. After changing the embedding model, use a new collection name and upload the documents again."));
        }

        return false;
    }

    private void EnsureVectorSize(ReadOnlyMemory<float> vector)
    {
        if (vector.Length != options.VectorSize)
        {
            throw new KnowledgeIndexException(string.Create(
                CultureInfo.InvariantCulture,
                $"A vector has {vector.Length} numbers, but Qdrant:VectorSize is {options.VectorSize}. Set it to the embedding model's size (bge-m3: 1024, nomic-embed-text: 768)."));
        }
    }

    /// <summary>Turns Qdrant and gRPC errors into <see cref="KnowledgeIndexException"/> with advice the user can act on.</summary>
    private async Task<T> CallAsync<T>(Func<Task<T>> call, string action, CancellationToken cancellationToken)
    {
        try
        {
            return await call();
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
        {
            // gRPC reports the caller's cancellation as an error; keep it a cancellation, or processing
            // would mark the document failed when the API is merely shutting down.
            throw new OperationCanceledException("The Qdrant call was cancelled.", exception, cancellationToken);
        }
        catch (RpcException exception)
        {
            throw new KnowledgeIndexException(Explain(exception, action), exception);
        }
        catch (QdrantException exception)
        {
            throw new KnowledgeIndexException($"Qdrant could not {action}: {exception.Message}", exception);
        }
    }

    private string Explain(RpcException exception, string action) => exception.StatusCode switch
    {
        StatusCode.Unavailable or StatusCode.DeadlineExceeded =>
            $"Qdrant is not reachable at {options.Url} or did not answer within {options.RequestTimeout}. Is the container running?",
        StatusCode.Unauthenticated or StatusCode.PermissionDenied =>
            "Qdrant rejected the API key. Run scripts/set-api-secrets.ps1 again so the API uses QDRANT_API_KEY from infrastructure/.env.",
        _ => $"Qdrant could not {action}: {exception.Status.Detail}",
    };

    private static PointStruct ToPoint(KnowledgeChunk chunk)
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

    private static KnowledgeIndexHit ToHit(ScoredPoint point)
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Created Qdrant collection {Collection} for vectors of {VectorSize} numbers")]
    private static partial void LogCollectionCreated(ILogger logger, string collection, int vectorSize);
}
