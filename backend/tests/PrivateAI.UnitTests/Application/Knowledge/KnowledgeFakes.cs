using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.UnitTests.Application.Knowledge;

/// <summary>Returns a scripted extraction result and remembers what it was asked to read.</summary>
internal sealed class ScriptedTextExtractor(TextExtractionResult result) : IDocumentTextExtractor
{
    public int CallCount { get; private set; }

    public DocumentKind? LastKind { get; private set; }

    public byte[]? LastContent { get; private set; }

    public static ScriptedTextExtractor Returning(params ExtractedSection[] sections) => new(new ExtractedText(sections));

    public static ScriptedTextExtractor Failing(string reason) => new(new ExtractionFailed(reason));

    public async Task<TextExtractionResult> ExtractAsync(
        DocumentKind kind, Stream content, CancellationToken cancellationToken)
    {
        CallCount++;
        LastKind = kind;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        LastContent = copy.ToArray();
        return result;
    }
}

/// <summary>Makes one chunk per section, or returns scripted chunks, and remembers its input.</summary>
internal sealed class FakeTextChunker : ITextChunker
{
    public IReadOnlyList<TextChunk>? Script { get; set; }

    public string Rules { get; init; } = "one chunk per section";

    public DocumentKind? LastKind { get; private set; }

    public IReadOnlyList<DocumentSection>? LastSections { get; private set; }

    public IReadOnlyList<TextChunk> Split(DocumentKind kind, IReadOnlyList<DocumentSection> sections)
    {
        LastKind = kind;
        LastSections = sections;
        return Script ?? [.. sections.Select((section, index) => new TextChunk(index, section.PageNumber, null, "\n\n", section.Text))];
    }
}

/// <summary>
/// Produces a recognisable vector per text: [text length, call number]. Can fail on a given batch or
/// return too few vectors, to test how processing reacts.
/// </summary>
internal sealed class FakeTextEmbedder : ITextEmbedder
{
    private readonly List<IReadOnlyList<string>> _documentBatches = [];

    public IReadOnlyList<IReadOnlyList<string>> DocumentBatches => _documentBatches;

    public static ReadOnlyMemory<float> QueryVector { get; } = new[] { 0.5f, 0.5f };

    public EmbeddingRecipe Recipe { get; init; } = new("test-model", "", "");

    public List<string> Queries { get; } = [];

    /// <summary>What each question was embedded with, in the order of <see cref="Queries"/>.</summary>
    public List<EmbeddingRecipe> QueryRecipes { get; } = [];

    /// <summary>Thrown when the batch with this number (starting at 1) is requested.</summary>
    public (int Batch, Exception Failure)? FailOnBatch { get; set; }

    public Exception? QueryFailure { get; set; }

    public bool DropLastVector { get; set; }

    /// <summary>Called with the batch number (starting at 1) after each batch is embedded.</summary>
    public Action<int>? OnBatch { get; set; }

    public static ReadOnlyMemory<float> VectorFor(string text, int batchNumber) => new[] { (float)text.Length, batchNumber };

    public Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedDocumentsAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        _documentBatches.Add([.. texts]);
        var batchNumber = _documentBatches.Count;
        if (FailOnBatch is { } failure && failure.Batch == batchNumber)
        {
            throw failure.Failure;
        }

        var vectors = texts.Select(text => VectorFor(text, batchNumber)).ToList();
        if (DropLastVector)
        {
            vectors.RemoveAt(vectors.Count - 1);
        }

        OnBatch?.Invoke(batchNumber);

        return Task.FromResult<IReadOnlyList<ReadOnlyMemory<float>>>(vectors);
    }

    public Task<ReadOnlyMemory<float>> EmbedQueryAsync(string text, EmbeddingRecipe recipe, CancellationToken cancellationToken)
    {
        Queries.Add(text);
        QueryRecipes.Add(recipe);
        return QueryFailure is null
            ? Task.FromResult(QueryVector)
            : Task.FromException<ReadOnlyMemory<float>>(QueryFailure);
    }
}

/// <summary>
/// Index in memory. Logs every call in order, so tests can check deletes happen before writes. Unless a test says otherwise,
/// it was built with the recipe of <see cref="FakeTextEmbedder"/> and <see cref="FakeTextChunker"/>.
/// </summary>
internal sealed class InMemoryKnowledgeIndex : IKnowledgeIndex
{
    private List<KnowledgeChunk> _chunks = [];

    public IReadOnlyList<KnowledgeChunk> Chunks => _chunks;

    /// <summary>What the index in use was built with; <c>null</c> when there is none.</summary>
    public IndexRecipe? Recipe { get; set; } = CurrentRecipe;

    public static IndexRecipe CurrentRecipe => IndexRecipe.Of(new FakeTextEmbedder(), new FakeTextChunker());

    public List<string> Calls { get; } = [];

    public IReadOnlyList<KnowledgeIndexHit> SearchHits { get; set; } = [];

    /// <summary>What a search on codes finds, whatever the codes are.</summary>
    public IReadOnlyList<KnowledgeIndexHit> CodeHits { get; set; } = [];

    /// <summary>What a search on words finds, whatever the question is.</summary>
    public IReadOnlyList<KnowledgeIndexHit> WordHits { get; set; } = [];

    public (ReadOnlyMemory<float> Vector, int Limit, double MinScore)? LastSearch { get; private set; }

    /// <summary>The last search on words; <c>null</c> when it was left out.</summary>
    public (string Text, int Limit, double MinScore)? LastWordSearch { get; private set; }

    /// <summary>The last search on codes; <c>null</c> when only the closest chunks were looked for.</summary>
    public (ReadOnlyMemory<float> Vector, IReadOnlyCollection<string> Codes, int Limit)? LastCodeSearch { get; private set; }

    public TenantId? LastTenant { get; private set; }

    public Exception? Failure { get; set; }

    public Task<IndexRecipe?> FindRecipeAsync(CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        return Task.FromResult(Recipe);
    }

    public Task<IKnowledgeIndexBuild> BeginBuildAsync(IndexRecipe recipe, CancellationToken cancellationToken)
    {
        Calls.Add("begin build");
        ThrowIfFailing();
        return Task.FromResult<IKnowledgeIndexBuild>(new Build(this, recipe));
    }

    public Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken)
    {
        Calls.Add($"upsert {chunks.Count}");
        ThrowIfFailing();
        _chunks.AddRange(chunks);
        return Task.CompletedTask;
    }

    public Task DeleteDocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        Calls.Add($"delete {documentId}");
        ThrowIfFailing();
        _chunks.RemoveAll(chunk => chunk.DocumentId == documentId);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<KnowledgeIndexHit>> SearchAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, int limit, double minScore, CancellationToken cancellationToken)
    {
        LastTenant = tenant;
        Calls.Add("search");
        ThrowIfFailing();
        LastSearch = (queryVector, limit, minScore);
        return Task.FromResult(SearchHits);
    }

    public Task<IReadOnlyList<KnowledgeIndexHit>> SearchCodesAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, IReadOnlyCollection<string> codes, int limit, CancellationToken cancellationToken)
    {
        LastTenant = tenant;
        Calls.Add("search codes");
        ThrowIfFailing();
        LastCodeSearch = (queryVector, codes, limit);
        return Task.FromResult(CodeHits);
    }

    public Task<IReadOnlyList<KnowledgeIndexHit>> SearchWordsAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, string text, int limit, double minScore, CancellationToken cancellationToken)
    {
        LastTenant = tenant;
        Calls.Add("search words");
        ThrowIfFailing();
        LastWordSearch = (text, limit, minScore);
        return Task.FromResult(WordHits);
    }

    public Task<IReadOnlyDictionary<ChunkPlace, TextChunk>> ReadAsync(
        IReadOnlyCollection<ChunkPlace> places, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<ChunkPlace, TextChunk>>(_chunks
            .Where(chunk => places.Contains(new ChunkPlace(chunk.DocumentId, chunk.Content.Index)))
            .ToDictionary(chunk => new ChunkPlace(chunk.DocumentId, chunk.Content.Index), chunk => chunk.Content));

    public void Seed(params KnowledgeChunk[] chunks) => _chunks.AddRange(chunks);

    private void ThrowIfFailing()
    {
        if (Failure is not null)
        {
            throw Failure;
        }
    }

    /// <summary>A new index next to the one in use, which it replaces when finished.</summary>
    private sealed class Build(InMemoryKnowledgeIndex index, IndexRecipe recipe) : IKnowledgeIndexBuild
    {
        private readonly List<KnowledgeChunk> _built = [];

        public Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken)
        {
            index.Calls.Add($"build {chunks.Count}");
            index.ThrowIfFailing();
            _built.AddRange(chunks);
            return Task.CompletedTask;
        }

        public Task FinishAsync(CancellationToken cancellationToken)
        {
            index.Calls.Add("finish build");
            index.ThrowIfFailing();
            index._chunks = _built;
            index.Recipe = recipe;
            return Task.CompletedTask;
        }
    }
}

/// <summary>
/// Both repositories and the unit of work on one dictionary. Counts saves, and can act as if another request deleted a document or
/// saved the same file first.
/// </summary>
internal sealed class InMemoryKnowledgeDocumentRepository
    : IKnowledgeDocumentRepository, IKnowledgeDocumentReadOnlyRepository, IKnowledgeUnitOfWork
{
    private readonly Dictionary<Guid, KnowledgeDocument> _saved = [];
    private readonly List<KnowledgeDocument> _added = [];

    public int SaveCount { get; private set; }

    public IReadOnlyCollection<KnowledgeDocument> Documents => _saved.Values;

    /// <summary>Saved by "another request" during the next save, so the content hash is taken.</summary>
    public KnowledgeDocument? SavedConcurrently { get; set; }

    /// <summary>Removed by "another request" just before the next save.</summary>
    public Guid? DeletedConcurrently { get; set; }

    /// <summary>Thrown by <see cref="ListUnfinishedAsync"/>, like a database that is down.</summary>
    public Exception? ListFailure { get; set; }

    /// <summary>Documents whose loading throws, like a database failing in the middle of processing.</summary>
    public HashSet<Guid> CrashOnGet { get; } = [];

    public void Seed(KnowledgeDocument document) => _saved[document.Id] = document;

    public Task<KnowledgeDocument?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        CrashOnGet.Contains(id)
            ? throw new InvalidOperationException($"Loading {id} failed.")
            : Task.FromResult(_saved.GetValueOrDefault(id));

    public Task<IReadOnlyList<KnowledgeDocumentSummary>> ListAsync(int limit, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not used by the use case tests.");

    public Task<IReadOnlyList<UnfinishedDocument>> ListUnfinishedAsync(CancellationToken cancellationToken) =>
        ListFailure is not null
            ? throw ListFailure
            : Task.FromResult<IReadOnlyList<UnfinishedDocument>>([.. _saved.Values
                .Where(document => document.Status == DocumentStatus.Processing || document is { Status: DocumentStatus.Replaced, ChunkCount: > 0 })
                .OrderBy(document => document.UploadedAt)
                .Select(UnfinishedDocument.From)
                .Concat(Deleting.Values)]);

    public Task<KnowledgeDocumentSummary?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken) =>
        Task.FromResult(_saved.Values
            .Where(document => document.ContentHash == contentHash)
            .Select(KnowledgeDocumentSummary.From)
            .FirstOrDefault());

    public Task<IReadOnlyDictionary<Guid, CitedDocument>> GetReadyAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, CitedDocument>>(_saved.Values
            .Where(document => ids.Contains(document.Id) && document.Status == DocumentStatus.Ready)
            .ToDictionary(document => document.Id, document => new CitedDocument(document.FileName, document.Version, document.UploadedAt)));

    public Task<bool> AnyReadyAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_saved.Values.Any(document => document.Status == DocumentStatus.Ready));

    public void Add(KnowledgeDocument document) => _added.Add(document);

    public Task<KnowledgeDocumentSummary?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_saved.TryGetValue(id, out var document) ? KnowledgeDocumentSummary.From(document) : null);

    public Task<KnowledgeDocumentSummary?> FindByFileNameAsync(string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(_saved.Values
            .Where(document => document.Status is DocumentStatus.Ready or DocumentStatus.Processing
                && document.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(document => document.Status == DocumentStatus.Ready)
            .ThenByDescending(document => document.UploadedAt)
            .Select(KnowledgeDocumentSummary.From)
            .FirstOrDefault());

    /// <summary>Documents marked as being deleted; nothing else sees them.</summary>
    public Dictionary<Guid, UnfinishedDocument> Deleting { get; } = [];

    public Task<UnfinishedDocument?> MarkDeletingAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!_saved.Remove(id, out var document))
        {
            return Task.FromResult<UnfinishedDocument?>(null);
        }

        Deleting[id] = UnfinishedDocument.From(document) with { Status = DocumentStatus.Deleting };
        return Task.FromResult<UnfinishedDocument?>(Deleting[id]);
    }

    public Task<DocumentStatus?> GetStatusAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Deleting.ContainsKey(id) ? DocumentStatus.Deleting : _saved.GetValueOrDefault(id)?.Status);

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        Deleting.Remove(id);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Guid>> ListReadyOfEveryTenantAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. _saved.Values
            .Where(document => document.Status == DocumentStatus.Ready)
            .OrderBy(document => document.UploadedAt)
            .Select(document => document.Id)]);

    public Task<KnowledgeDocument?> ReadOfAnyTenantAsync(Guid id, CancellationToken cancellationToken) => GetAsync(id, cancellationToken);

    /// <summary>The numbers of chunks a rebuild wrote, by document.</summary>
    public Dictionary<Guid, int> ChunkCounts { get; } = [];

    public Task SetChunkCountAsync(Guid id, int chunkCount, CancellationToken cancellationToken)
    {
        ChunkCounts[id] = chunkCount;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        if (SavedConcurrently is { } winner)
        {
            SavedConcurrently = null;
            _saved[winner.Id] = winner;
            if (_added.Any(document => document.ContentHash == winner.ContentHash))
            {
                _added.Clear();
                throw new DuplicateKnowledgeDocumentException(winner.ContentHash, new InvalidOperationException("unique index"));
            }

            if (winner.ReplacesId is { } replacesId && _added.Any(document => document.ReplacesId == replacesId))
            {
                _added.Clear();
                throw new DocumentAlreadyReplacedException(replacesId, new InvalidOperationException("unique index"));
            }
        }

        if (DeletedConcurrently is { } deletedId)
        {
            DeletedConcurrently = null;
            _saved.Remove(deletedId);
            throw new KnowledgeDocumentDeletedException(deletedId, new InvalidOperationException("0 rows affected"));
        }

        foreach (var document in _added)
        {
            _saved[document.Id] = document;
        }

        _added.Clear();
        return Task.CompletedTask;
    }
}

/// <summary>Remembers which documents were handed to background processing.</summary>
internal sealed class RecordingProcessingScheduler : IDocumentProcessingScheduler
{
    public List<UnfinishedDocument> Scheduled { get; } = [];

    public void Schedule(UnfinishedDocument document) => Scheduled.Add(document);
}

/// <summary>Builds chunks and hits for tests: without a heading, a paragraph of their own.</summary>
internal static class TestChunks
{
    private static readonly float[] SomeVector = [1f];

    public static KnowledgeChunk Of(KnowledgeDocument document, TextChunk content) =>
        new(document.TenantId, document.OwnerId, document.Id, content, SomeVector, DocumentCodes.KeysIn(content.Heading, content.Text));

    public static KnowledgeChunk Of(KnowledgeDocument document, int index, int? page, string text) => Of(document, Text(index, page, text));

    public static KnowledgeIndexHit Hit(Guid documentId, int index, int? page, string text, double score) => new(documentId, Text(index, page, text), score);

    private static TextChunk Text(int index, int? page, string text) => new(index, page, null, "\n\n", text);
}

/// <summary>Builds documents for tests.</summary>
internal static class TestDocuments
{
    public static KnowledgeDocument Upload(
        string fileName = "sop-mold.pdf",
        DateTimeOffset? at = null,
        DocumentKind kind = DocumentKind.Pdf,
        params DocumentSection[] sections) =>
        KnowledgeDocument.Upload(
            fileName,
            kind,
            sizeBytes: 1024,
            contentHash: HashOf(fileName),
            sections.Length > 0 ? sections : [new DocumentSection(1, "Prosedur ganti mold.")],
            at ?? new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero));

    public static KnowledgeDocument UploadedBy(ICurrentUser user, string fileName) =>
        KnowledgeDocument.Upload(
            user.UserId,
            user.TenantId,
            fileName,
            DocumentKind.Pdf,
            sizeBytes: 1024,
            contentHash: HashOf(fileName),
            sections: [new DocumentSection(1, "Prosedur ganti mold.")],
            now: new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero));

    public static KnowledgeDocument Ready(string fileName, DateTimeOffset? at = null)
    {
        var document = Upload(fileName, at);
        document.MarkReady(1, document.UploadedAt);
        return document;
    }

    /// <summary>A newer version of a document, still being processed.</summary>
    public static KnowledgeDocument NewVersionOf(KnowledgeDocument document, string fileName = "sop-mold-baru.pdf") =>
        KnowledgeDocument.Upload(
            fileName,
            DocumentKind.Pdf,
            sizeBytes: 1024,
            contentHash: HashOf(fileName),
            [new DocumentSection(1, "Prosedur ganti mold yang baru.")],
            document.UploadedAt.AddDays(1),
            new PreviousVersion(document.Id, document.Version));

    /// <summary>A valid, distinct SHA-256 per name, so seeded documents never look like duplicates.</summary>
    public static string HashOf(string name) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)));
}
