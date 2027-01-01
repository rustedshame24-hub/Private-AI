using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using static Qdrant.Client.Grpc.Conditions;

namespace PrivateAI.RAG.Qdrant;

/// <summary>
/// <see cref="IKnowledgeIndex"/> on Qdrant. Every index is a collection of its own, which stores the recipe it was built
/// with, and an alias names the one in use. Putting a new one in use only moves the alias, so a search never sees half of it.
/// </summary>
internal sealed partial class QdrantKnowledgeIndex(QdrantClient client, QdrantOptions options, ILogger<QdrantKnowledgeIndex> logger)
    : IKnowledgeIndex
{
    /// <summary>
    /// The BM25 score of one word that is in about 5% of the chunks (ln 20), or of a few that are less rare. Measured: without
    /// it "berapa suhu di Tokyo sekarang?" found the temperature of machines. With fewer than some 25 chunks no word is that
    /// rare, and the words add nothing; the closest chunks are then nearly all there is anyway.
    /// </summary>
    private const float MinWordScore = 3;

    private readonly QdrantCalls _calls = new(options);

    /// <summary>The index the alias names. Read once: only this application moves the alias.</summary>
    private volatile ActiveIndex? _active;

    /// <summary>Qdrant refuses an alias with the name of a collection, and before R3 the collection itself had the configured name.</summary>
    private string Alias => $"{options.CollectionName}_active";

    public async Task<IndexRecipe?> FindRecipeAsync(CancellationToken cancellationToken) =>
        (await FindActiveAsync(cancellationToken))?.Recipe;

    public async Task<IKnowledgeIndexBuild> BeginBuildAsync(IndexRecipe recipe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        var name = string.Create(CultureInfo.InvariantCulture, $"{options.CollectionName}_b{DateTimeOffset.UtcNow.UtcTicks}");
        await _calls.RunAsync(
            async () =>
            {
                var inUse = await FindActiveNameAsync(cancellationToken);
                foreach (var unfinished in await ListOwnAsync(cancellationToken))
                {
                    if (unfinished != inUse && unfinished != options.CollectionName)
                    {
                        await client.DeleteCollectionAsync(unfinished, cancellationToken: cancellationToken);
                    }
                }

                await client.CreateCollectionAsync(
                    name,
                    new VectorParams { Size = (ulong)options.VectorSize, Distance = Distance.Cosine },
                    QdrantRecipe.ToMetadata(recipe),
                    cancellationToken: cancellationToken);

                // Every search filters on the tenant, some on a code, and deleting on the document; indexed, they stay fast as chunks pile up.
                await client.CreatePayloadIndexAsync(
                    name,
                    QdrantChunk.TenantIdField,
                    PayloadSchemaType.Keyword,
                    new PayloadIndexParams { KeywordIndexParams = new KeywordIndexParams { IsTenant = true } },
                    cancellationToken: cancellationToken);
                await client.CreatePayloadIndexAsync(name, QdrantChunk.CodesField, PayloadSchemaType.Keyword, cancellationToken: cancellationToken);
                await client.CreatePayloadIndexAsync(
                    name,
                    QdrantChunk.TextField,
                    PayloadSchemaType.Text,
                    new PayloadIndexParams
                    {
                        TextIndexParams = new TextIndexParams
                        {
                            Tokenizer = TokenizerType.Word,
                            Lowercase = true,
                            Scoring = new TextScoringParams { Type = TextScoringType.Bm25 },
                        },
                    },
                    cancellationToken: cancellationToken);
                return await client.CreatePayloadIndexAsync(
                    name, QdrantChunk.DocumentIdField, PayloadSchemaType.Keyword, cancellationToken: cancellationToken);
            },
            "prepare a new index",
            cancellationToken);
        return new Build(this, name, recipe);
    }

    public async Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chunks);

        if (chunks.Count > 0)
        {
            await StoreAsync(Alias, (await GetActiveAsync(cancellationToken)).VectorSize, chunks, cancellationToken);
        }
    }

    public async Task DeleteDocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (await FindActiveAsync(cancellationToken) is not null)
        {
            await _calls.RunAsync(
                () => client.DeleteAsync(
                    Alias, MatchKeyword(QdrantChunk.DocumentIdField, documentId.ToString()), wait: true, cancellationToken: cancellationToken),
                "delete a document's chunks",
                cancellationToken);
        }
    }

    public Task<IReadOnlyList<KnowledgeIndexHit>> SearchAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, int limit, double minScore, CancellationToken cancellationToken) =>
        QueryAsync(queryVector, OfTenant(tenant), limit, (float)minScore, cancellationToken);

    public Task<IReadOnlyList<KnowledgeIndexHit>> SearchCodesAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, IReadOnlyCollection<string> codes, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        ArgumentOutOfRangeException.ThrowIfZero(codes.Count);

        return QueryAsync(queryVector, OfTenant(tenant) & Match(QdrantChunk.CodesField, [.. codes]), limit, minScore: null, cancellationToken);
    }

    public Task<IReadOnlyList<KnowledgeIndexHit>> SearchWordsAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, string text, int limit, double minScore, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        // The words choose the candidates; the vector then gives them the same kind of score as the other searches.
        var sameWords = new PrefetchQuery
        {
            Query = new TextQuery { Query = text },
            Using = QdrantChunk.TextField,
            Filter = OfTenant(tenant),
            ScoreThreshold = MinWordScore,
            Limit = (ulong)limit,
        };
        return QueryAsync(queryVector, OfTenant(tenant), limit, (float)minScore, cancellationToken, sameWords);
    }

    private static Condition OfTenant(TenantId tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        return MatchKeyword(QdrantChunk.TenantIdField, tenant.Value.ToString());
    }

    private async Task<IReadOnlyList<KnowledgeIndexHit>> QueryAsync(
        ReadOnlyMemory<float> queryVector,
        Filter filter,
        int limit,
        float? minScore,
        CancellationToken cancellationToken,
        PrefetchQuery? candidates = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        EnsureVectorSize(queryVector, (await GetActiveAsync(cancellationToken)).VectorSize);
        var points = await _calls.RunAsync(
            () => client.QueryAsync(
                Alias,
                query: queryVector.ToArray(),
                prefetch: candidates is null ? null : [candidates],
                filter: filter,
                scoreThreshold: minScore,
                limit: (ulong)limit,
                payloadSelector: true,
                cancellationToken: cancellationToken),
            "search",
            cancellationToken);
        return
        [
            .. points.Select(point =>
            {
                var (documentId, content) = QdrantChunk.Read(point.Id, point.Payload);
                return new KnowledgeIndexHit(documentId, content, point.Score);
            }),
        ];
    }

    public async Task<IReadOnlyDictionary<ChunkPlace, TextChunk>> ReadAsync(
        IReadOnlyCollection<ChunkPlace> places, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(places);

        if (places.Count == 0)
        {
            return new Dictionary<ChunkPlace, TextChunk>();
        }

        PointId[] ids = [.. places.Select(place => (PointId)QdrantPointId.For(place.DocumentId, place.Index))];
        var points = await _calls.RunAsync(
            () => client.RetrieveAsync(Alias, ids, withPayload: true, withVectors: false, cancellationToken: cancellationToken),
            "read chunks",
            cancellationToken);
        return points
            .Select(point => QdrantChunk.Read(point.Id, point.Payload))
            .ToDictionary(chunk => new ChunkPlace(chunk.DocumentId, chunk.Content.Index), chunk => chunk.Content);
    }

    private async Task<ActiveIndex> GetActiveAsync(CancellationToken cancellationToken) =>
        await FindActiveAsync(cancellationToken) ?? throw new SearchIndexException(SearchIndexError.Preparing, "The document index is being prepared. Try again in a moment.");

    private async Task<ActiveIndex?> FindActiveAsync(CancellationToken cancellationToken)
    {
        if (_active is { } known)
        {
            return known;
        }

        return _active = await _calls.RunAsync(
            async () =>
            {
                if (await FindActiveNameAsync(cancellationToken) is not { } name)
                {
                    return null;
                }

                var config = (await client.GetCollectionInfoAsync(name, cancellationToken)).Config;
                return QdrantRecipe.Read(config.Metadata) is { } recipe
                    ? new ActiveIndex(recipe, (int)config.Params.VectorsConfig.Params.Size)
                    : null;
            },
            "look up the index",
            cancellationToken);
    }

    private async Task<string?> FindActiveNameAsync(CancellationToken cancellationToken) =>
        (await client.ListAliasesAsync(cancellationToken)).FirstOrDefault(alias => alias.AliasName == Alias)?.CollectionName;

    /// <summary>The collections of this application: every index it built, and the one from before R3.</summary>
    private async Task<IReadOnlyList<string>> ListOwnAsync(CancellationToken cancellationToken) =>
    [
        .. (await client.ListCollectionsAsync(cancellationToken))
            .Where(name => Regex.IsMatch(name, $"^{Regex.Escape(options.CollectionName)}(_b[0-9]+)?$", RegexOptions.CultureInvariant)),
    ];

    private async Task StoreAsync(
        string collection, int vectorSize, IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken)
    {
        foreach (var chunk in chunks)
        {
            EnsureVectorSize(chunk.Vector, vectorSize);
        }

        await _calls.RunAsync(
            () => client.UpsertAsync(collection, [.. chunks.Select(QdrantChunk.ToPoint)], wait: true, cancellationToken: cancellationToken),
            "store chunks",
            cancellationToken);
    }

    /// <summary>Puts a finished build in use and removes every other index.</summary>
    private async Task ActivateAsync(string name, IndexRecipe recipe, CancellationToken cancellationToken)
    {
        await _calls.RunAsync(
            async () =>
            {
                List<AliasOperations> moves = [new() { CreateAlias = new CreateAlias { AliasName = Alias, CollectionName = name } }];
                if (await FindActiveNameAsync(cancellationToken) is not null)
                {
                    moves.Insert(0, new AliasOperations { DeleteAlias = new DeleteAlias { AliasName = Alias } });
                }

                await client.UpdateAliasesAsync(moves, cancellationToken: cancellationToken); // all of them at once
                return true;
            },
            "put the new index in use",
            cancellationToken);
        _active = new ActiveIndex(recipe, options.VectorSize);
        LogActivated(logger, name);

        try
        {
            foreach (var replaced in (await ListOwnAsync(cancellationToken)).Where(other => other != name))
            {
                await client.DeleteCollectionAsync(replaced, cancellationToken: cancellationToken);
            }
        }
        catch (Exception exception) when (QdrantCalls.IsQdrantFailure(exception))
        {
            // The new index already answers; what is left only takes space, and goes with the next build.
            LogCleanUpFailed(logger, exception);
        }
    }

    private static void EnsureVectorSize(ReadOnlyMemory<float> vector, int expected)
    {
        if (vector.Length != expected)
        {
            throw new SearchIndexException(string.Create(
                CultureInfo.InvariantCulture,
                $"A vector has {vector.Length} numbers, but the index stores vectors of {expected}. Set Qdrant:VectorSize to the embedding model's size (bge-m3: 1024, nomic-embed-text: 768)."));
        }
    }

    /// <param name="Recipe">What it was built with.</param>
    /// <param name="VectorSize">Numbers per vector.</param>
    private sealed record ActiveIndex(IndexRecipe Recipe, int VectorSize);

    private sealed class Build(QdrantKnowledgeIndex index, string name, IndexRecipe recipe) : IKnowledgeIndexBuild
    {
        public async Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(chunks);

            if (chunks.Count > 0)
            {
                await index.StoreAsync(name, index.VectorSize, chunks, cancellationToken);
            }
        }

        public Task FinishAsync(CancellationToken cancellationToken) => index.ActivateAsync(name, recipe, cancellationToken);
    }

    private int VectorSize => options.VectorSize;

    [LoggerMessage(Level = LogLevel.Information, Message = "Qdrant collection {Collection} is the document index in use")]
    private static partial void LogActivated(ILogger logger, string collection);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove the document index that was replaced; the next build removes it")]
    private static partial void LogCleanUpFailed(ILogger logger, Exception exception);
}
