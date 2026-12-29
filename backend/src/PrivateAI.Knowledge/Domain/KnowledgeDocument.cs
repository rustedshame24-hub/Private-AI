using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Knowledge.Domain;

/// <summary>
/// A file the user added to the knowledge base, with its extracted text. The original file is not
/// kept: the text is enough to answer questions and to index the document again later.
/// </summary>
/// <remarks>
/// Life cycle: <see cref="DocumentStatus.Processing"/> right after upload, then exactly once either
/// <see cref="DocumentStatus.Ready"/> or <see cref="DocumentStatus.Failed"/>. A failed document is
/// deleted and uploaded again rather than retried in place. A ready document becomes <see cref="DocumentStatus.Replaced"/>
/// when a newer version of it is ready, and stays so: deleting that newer version never brings the old rules back into force.
/// Deleting sets <see cref="DocumentStatus.Deleting"/> straight in the database, whatever the status was, so the text is never
/// loaded for it.
/// </remarks>
public sealed class KnowledgeDocument
{
    /// <summary>Longest file name kept as the document's label.</summary>
    public const int MaxFileNameLength = 255;

    /// <summary>Longest failure reason kept; longer ones are cut so a chatty error cannot bloat the table.</summary>
    public const int MaxFailureReasonLength = 500;

    /// <summary>Version of a document that replaces nothing.</summary>
    public const int FirstVersion = 1;

    private const int Sha256HexLength = 64;

    // Used only by EF Core to rebuild documents read from the database.
    private KnowledgeDocument()
    {
        OwnerId = null!;
        TenantId = null!;
        FileName = string.Empty;
        ContentHash = string.Empty;
        Sections = [];
    }

    private KnowledgeDocument(
        UserId ownerId,
        TenantId tenantId,
        string fileName,
        DocumentKind kind,
        long sizeBytes,
        string contentHash,
        IReadOnlyList<DocumentSection> sections,
        DateTimeOffset uploadedAt,
        PreviousVersion? previous)
    {
        Id = Guid.CreateVersion7(uploadedAt);
        OwnerId = ownerId;
        TenantId = tenantId;
        FileName = fileName;
        Kind = kind;
        SizeBytes = sizeBytes;
        ContentHash = contentHash;
        Sections = sections;
        Status = DocumentStatus.Processing;
        UploadedAt = uploadedAt;
        Version = previous is null ? FirstVersion : previous.Number + 1;
        ReplacesId = previous?.Id;
    }

    public Guid Id { get; private set; }

    /// <summary>Who uploaded it. Never changes.</summary>
    public UserId OwnerId { get; private set; }

    /// <summary>The organisation whose users may all see and ask it. Never changes.</summary>
    public TenantId TenantId { get; private set; }

    /// <summary>Name the file had on the user's computer. Only a label: never used as a path.</summary>
    public string FileName { get; private set; }

    public DocumentKind Kind { get; private set; }

    /// <summary>Size of the uploaded file in bytes.</summary>
    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the uploaded file, lowercase hex. Detects the same file uploaded twice.</summary>
    public string ContentHash { get; private set; }

    public DocumentStatus Status { get; private set; }

    /// <summary>Why processing failed; <c>null</c> unless <see cref="Status"/> is <see cref="DocumentStatus.Failed"/>.</summary>
    public string? FailureReason { get; private set; }

    /// <summary>1 for a document of its own, one more than the document it replaces for a new version.</summary>
    public int Version { get; private set; }

    /// <summary>
    /// The document this one is a newer version of; <c>null</c> when it is the first. That document may be deleted since.
    /// </summary>
    public Guid? ReplacesId { get; private set; }

    /// <summary>Number of chunks in the vector index; 0 until the document is ready and once a replaced one is cleaned up.</summary>
    public int ChunkCount { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    /// <summary>When processing finished, successfully or not; <c>null</c> while processing.</summary>
    public DateTimeOffset? ProcessedAt { get; private set; }

    /// <summary>The extracted text, in reading order.</summary>
    public IReadOnlyList<DocumentSection> Sections { get; private set; }

    /// <summary>Adds a document whose text was extracted; it still has to be chunked and indexed.</summary>
    /// <param name="owner">Who uploads it.</param>
    /// <param name="tenant">The organisation it belongs to.</param>
    /// <param name="fileName">Label shown to the user, at most <see cref="MaxFileNameLength"/> characters.</param>
    /// <param name="kind">Format the text was extracted from.</param>
    /// <param name="sizeBytes">Size of the uploaded file.</param>
    /// <param name="contentHash">SHA-256 of the uploaded file as 64 lowercase hex characters.</param>
    /// <param name="sections">Extracted text; at least one section.</param>
    /// <param name="now">Current time, passed in so the domain never reads the clock itself.</param>
    /// <param name="previous">The document this is a newer version of; <c>null</c> for a document of its own.</param>
    public static KnowledgeDocument Upload(
        UserId owner,
        TenantId tenant,
        string fileName,
        DocumentKind kind,
        long sizeBytes,
        string contentHash,
        IReadOnlyList<DocumentSection> sections,
        DateTimeOffset now,
        PreviousVersion? previous = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fileName.Length, MaxFileNameLength, nameof(fileName));
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown document kind.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        if (!IsSha256Hex(contentHash))
        {
            throw new ArgumentException("Content hash must be a SHA-256 value in lowercase hex.", nameof(contentHash));
        }

        ArgumentNullException.ThrowIfNull(sections);
        if (sections.Count == 0)
        {
            throw new ArgumentException("A document needs at least one section of text.", nameof(sections));
        }

        return new KnowledgeDocument(owner, tenant, fileName, kind, sizeBytes, contentHash, [.. sections], now, previous);
    }

    /// <summary>Every chunk is indexed: the document can now be searched.</summary>
    /// <exception cref="InvalidOperationException">Processing already finished.</exception>
    public void MarkReady(int chunkCount, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkCount);
        EnsureProcessing();

        Status = DocumentStatus.Ready;
        ChunkCount = chunkCount;
        ProcessedAt = now;
    }

    /// <summary>Processing stopped for good; the reason is shown to the user.</summary>
    /// <exception cref="InvalidOperationException">Processing already finished.</exception>
    public void MarkFailed(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsureProcessing();

        Status = DocumentStatus.Failed;
        FailureReason = reason.Length <= MaxFailureReasonLength ? reason : reason[..MaxFailureReasonLength];
        ProcessedAt = now;
    }

    /// <summary>A newer version of this document is ready, so this one is no longer searched.</summary>
    /// <exception cref="InvalidOperationException">The document is not ready, so there was nothing to replace.</exception>
    public void MarkReplaced()
    {
        if (Status != DocumentStatus.Ready)
        {
            throw new InvalidOperationException($"Document {Id} cannot be replaced: it is {Status}.");
        }

        Status = DocumentStatus.Replaced;
    }

    private void EnsureProcessing()
    {
        if (Status != DocumentStatus.Processing)
        {
            throw new InvalidOperationException($"Document {Id} already finished processing with status {Status}.");
        }
    }

    private static bool IsSha256Hex(string? value) =>
        value is { Length: Sha256HexLength } && value.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');
}
