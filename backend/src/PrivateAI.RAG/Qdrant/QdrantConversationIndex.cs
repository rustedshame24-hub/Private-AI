using Microsoft.Extensions.Logging;
using PrivateAI.Memory.Application;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using static Qdrant.Client.Grpc.Conditions;

namespace PrivateAI.RAG.Qdrant;

/// <summary>
/// <see cref="IConversationIndex"/> on Qdrant: one collection, a point for every topic, and no text in it. The collection says what
/// it was made with. When that is not how vectors are made today it is made anew and empty: filling it again takes
/// seconds to minutes, so unlike the document index there is no old one that goes on answering.
/// </summary>
internal sealed partial class QdrantConversationIndex(
    QdrantClient client, QdrantOptions options, EmbeddingRecipe embedding, ILogger<QdrantConversationIndex> logger)
    : IConversationIndex, IDisposable
{
    /// <summary>Raise it when what a point has changes, or what a conversation is found by.</summary>
    private const int Schema = 1;

    private const string TenantIdField = "tenant_id";
    private const string OwnerIdField = "owner_id";
    private const string ConversationIdField = "conversation_id";
    private const string SequenceField = "sequence";
    private const string VersionField = "version";

    /// <summary>The number of a point among those of its conversation. The first one has the version.</summary>
    private const string PartField = "part";

    private const string RecipeField = "made_with";
    private const uint VersionsPerRequest = 256;

    private readonly QdrantCalls _calls = new(options);
    private readonly SemaphoreSlim _checking = new(1, 1);

    /// <summary>Whether the collection is there and made the right way. Looked up once: only this application changes it.</summary>
    private volatile bool _isReady;

    private string Name => options.ConversationsCollectionName;

    private string Recipe => string.Join('|', Schema, options.VectorSize, embedding.Model, embedding.DocumentPrefix, embedding.QueryPrefix);

    public Task<IReadOnlyDictionary<Guid, string>> ListVersionsAsync(CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyDictionary<Guid, string>>(
            async () =>
            {
                var versions = new Dictionary<Guid, string>();
                PointId? next = null;
                do
                {
                    var page = await client.ScrollAsync(
                        Name, Match(PartField, 0), limit: VersionsPerRequest, offset: next, payloadSelector: true, cancellationToken: cancellationToken);
                    foreach (var point in page.Result)
                    {
                        versions[Guid.Parse(point.Payload[ConversationIdField].StringValue)] = point.Payload[VersionField].StringValue;
                    }

                    next = page.NextPageOffset;
                }
                while (next is not null);

                return versions;
            },
            "list the indexed conversations",
            cancellationToken);

    public async Task ReplaceAsync(IndexedConversation conversation, IReadOnlyList<TopicVector> topics, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(topics);
        ArgumentOutOfRangeException.ThrowIfZero(topics.Count);

        if (topics.FirstOrDefault(topic => topic.Vector.Length != options.VectorSize) is { } other)
        {
            throw new SearchIndexException(
                $"A vector has {other.Vector.Length} numbers, but Qdrant:VectorSize is {options.VectorSize}. Set it to the embedding model's size (bge-m3: 1024, nomic-embed-text: 768).");
        }

        // What it has too many goes first and the rest is written over, so that it can be found at any moment. When it stops in between
        // it has the version of before, and is indexed again.
        await RunAsync(
            async () =>
            {
                await client.DeleteAsync(
                    Name,
                    OfConversations([conversation.Id]) & Range(PartField, new global::Qdrant.Client.Grpc.Range { Gte = topics.Count }),
                    wait: true,
                    cancellationToken: cancellationToken);
                return await client.UpsertAsync(
                    Name, [.. topics.Select((topic, part) => ToPoint(conversation, topic, part))], wait: true, cancellationToken: cancellationToken);
            },
            "store a conversation's topics",
            cancellationToken);
    }

    public async Task RemoveAsync(IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversationIds);

        if (conversationIds.Count > 0)
        {
            await RunAsync(
                () => client.DeleteAsync(Name, OfConversations(conversationIds), wait: true, cancellationToken: cancellationToken),
                "remove conversations",
                cancellationToken);
        }
    }

    public Task<IReadOnlyList<TopicHit>> SearchAsync(
        UserId owner, TenantId tenant, ReadOnlyMemory<float> question, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        return RunAsync<IReadOnlyList<TopicHit>>(
            async () =>
            [
                .. (await client.QueryAsync(
                        Name,
                        query: question.ToArray(),
                        filter: MatchKeyword(TenantIdField, tenant.Value.ToString()) & MatchKeyword(OwnerIdField, owner.Value.ToString()),
                        limit: (ulong)limit,
                        payloadSelector: true,
                        cancellationToken: cancellationToken))
                    .Select(point => new TopicHit(
                        Guid.Parse(point.Payload[ConversationIdField].StringValue),
                        point.Payload.TryGetValue(SequenceField, out var sequence) ? (int)sequence.IntegerValue : null,
                        point.Score)),
            ],
            "search the earlier conversations",
            cancellationToken);
    }

    public void Dispose() => _checking.Dispose();

    private static Condition OfConversations(IReadOnlyCollection<Guid> ids) => Match(ConversationIdField, [.. ids.Select(id => id.ToString())]);

    private static PointStruct ToPoint(IndexedConversation conversation, TopicVector topic, int part)
    {
        var point = new PointStruct
        {
            Id = QdrantPointId.For(conversation.Id, part),
            Vectors = topic.Vector.ToArray(),
            Payload =
            {
                [TenantIdField] = conversation.TenantId.Value.ToString(),
                [OwnerIdField] = conversation.OwnerId.Value.ToString(),
                [ConversationIdField] = conversation.Id.ToString(),
                [PartField] = part,
            },
        };

        if (topic.Sequence is { } sequence)
        {
            point.Payload[SequenceField] = sequence;
        }

        if (part == 0)
        {
            point.Payload[VersionField] = conversation.Version;
        }

        return point;
    }

    private async Task<T> RunAsync<T>(Func<Task<T>> call, string action, CancellationToken cancellationToken)
    {
        await MakeReadyAsync(cancellationToken);
        return await _calls.RunAsync(call, action, cancellationToken);
    }

    private async Task MakeReadyAsync(CancellationToken cancellationToken)
    {
        if (_isReady)
        {
            return;
        }

        await _checking.WaitAsync(cancellationToken);
        try
        {
            _isReady = _isReady || await _calls.RunAsync(() => FindOrCreateAsync(cancellationToken), "prepare the index of conversations", cancellationToken);
        }
        finally
        {
            _checking.Release();
        }
    }

    private async Task<bool> FindOrCreateAsync(CancellationToken cancellationToken)
    {
        if (await client.CollectionExistsAsync(Name, cancellationToken))
        {
            var config = (await client.GetCollectionInfoAsync(Name, cancellationToken)).Config;
            if (config.Metadata.TryGetValue(RecipeField, out var madeWith) && madeWith.StringValue == Recipe)
            {
                return true;
            }

            await client.DeleteCollectionAsync(Name, cancellationToken: cancellationToken);
            LogOutdated(logger, Name);
        }

        await client.CreateCollectionAsync(
            Name,
            new VectorParams { Size = (ulong)options.VectorSize, Distance = Distance.Cosine },
            new Dictionary<string, Value> { [RecipeField] = Recipe },
            cancellationToken: cancellationToken);

        // Every search is about one user. Everything else looks for a conversation, or for the first point of each.
        await client.CreatePayloadIndexAsync(
            Name,
            OwnerIdField,
            PayloadSchemaType.Keyword,
            new PayloadIndexParams { KeywordIndexParams = new KeywordIndexParams { IsTenant = true } },
            cancellationToken: cancellationToken);
        await client.CreatePayloadIndexAsync(Name, TenantIdField, PayloadSchemaType.Keyword, cancellationToken: cancellationToken);
        await client.CreatePayloadIndexAsync(Name, ConversationIdField, PayloadSchemaType.Keyword, cancellationToken: cancellationToken);
        await client.CreatePayloadIndexAsync(Name, PartField, PayloadSchemaType.Integer, cancellationToken: cancellationToken);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Qdrant collection {Collection} was made with other settings and is made anew from the conversations")]
    private static partial void LogOutdated(ILogger logger, string collection);
}
