using System.Globalization;
using System.Security.Cryptography;
using Mediator;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.UploadDocument;

/// <summary>
/// Use case "the user uploads a document": read the file, extract and clean its text, store it, and hand it to
/// background processing. The file name is already checked by <see cref="UploadDocumentValidator"/>, so a file of the
/// wrong type is never read. A newer version is stored next to the document it replaces, which stays in force until the
/// newer one is ready.
/// </summary>
public sealed class UploadDocumentHandler(
    IKnowledgeDocumentRepository repository,
    IKnowledgeUnitOfWork unitOfWork,
    ICurrentUser user,
    IDocumentTextExtractor extractor,
    IDocumentProcessingScheduler scheduler,
    KnowledgeOptions options,
    TimeProvider timeProvider) : ICommandHandler<UploadDocumentCommand, Validated<UploadDocumentOutcome>>
{
    private const int CopyBufferBytes = 81_920;

    public async ValueTask<Validated<UploadDocumentOutcome>> Handle(UploadDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var content = await ReadAtMostAsync(command.Content, options.MaxUploadBytes, cancellationToken);
        if (content is null)
        {
            return Refused($"File must be at most {FormatSize(options.MaxUploadBytes)}.");
        }

        return content.Length == 0
            ? Refused("File is empty.")
            : Validated.Accept(await StoreAsync(command, content, cancellationToken));
    }

    private static Validated<UploadDocumentOutcome> Refused(string error) =>
        Validated.Reject<UploadDocumentOutcome>(new InvalidInput(UploadDocumentValidator.FileField, error));

    private async Task<UploadDocumentOutcome> StoreAsync(UploadDocumentCommand command, byte[] content, CancellationToken cancellationToken)
    {
        var fileName = UploadText.CleanFileName(command.FileName);
        var kind = DocumentFileTypes.KindOf(fileName);
        var contentHash = Convert.ToHexStringLower(SHA256.HashData(content));
        var previous = command.ReplacesId is { } replacesId ? await repository.FindAsync(replacesId, cancellationToken) : null;
        if (await FindConflictAsync(command, fileName, contentHash, previous, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        using var stream = new MemoryStream(content, writable: false);
        var extraction = await extractor.ExtractAsync(kind, stream, cancellationToken);
        if (ReadSections(extraction, out var sections) is { } unreadable)
        {
            return unreadable;
        }

        var document = KnowledgeDocument.Upload(
            user.UserId,
            user.TenantId,
            fileName,
            kind,
            content.Length,
            contentHash,
            sections,
            timeProvider.GetUtcNow(),
            previous is null ? null : new PreviousVersion(previous.Id, previous.Version));
        repository.Add(document);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateKnowledgeDocumentException)
        {
            // A parallel upload of the same file won the race; report it like any other duplicate.
            var winner = await repository.FindByContentHashAsync(contentHash, cancellationToken)
                ?? throw new InvalidOperationException($"Duplicate of {contentHash} reported but not found.");
            return new DuplicateDocument(winner);
        }
        catch (DocumentAlreadyReplacedException replaced)
        {
            return new DocumentNotReplaceable(replaced.DocumentId);
        }

        scheduler.Schedule(UnfinishedDocument.From(document));
        return new DocumentAccepted(KnowledgeDocumentSummary.From(document));
    }

    /// <summary>What another document already takes: this content, this name, or the place of the one to replace.</summary>
    private async Task<UploadDocumentOutcome?> FindConflictAsync(
        UploadDocumentCommand command,
        string fileName,
        string contentHash,
        KnowledgeDocumentSummary? previous,
        CancellationToken cancellationToken)
    {
        if (await repository.FindByContentHashAsync(contentHash, cancellationToken) is { } sameContent)
        {
            return new DuplicateDocument(sameContent);
        }

        if (command.ReplacesId is { } replacesId)
        {
            return previous?.Status == DocumentStatus.Ready ? null : new DocumentNotReplaceable(replacesId);
        }

        return !command.KeepBoth && await repository.FindByFileNameAsync(fileName, cancellationToken) is { } sameName
            ? new SameFileName(sameName)
            : null;
    }

    private UnreadableDocument? ReadSections(TextExtractionResult extraction, out List<DocumentSection> sections)
    {
        sections = extraction is ExtractedText text ? UploadText.CleanSections(text.Sections) : [];
        return extraction switch
        {
            ExtractionFailed failed => new UnreadableDocument(failed.Reason),
            ExtractedText => ValidateText(sections),
            _ => throw new InvalidOperationException($"Unknown extraction result {extraction.GetType().Name}."),
        };
    }

    private UnreadableDocument? ValidateText(List<DocumentSection> sections)
    {
        if (sections.Count == 0)
        {
            return new UnreadableDocument(
                "The document contains no readable text. Scanned documents need OCR, which is not supported yet.");
        }

        var characters = sections.Sum(section => (long)section.Text.Length);
        return characters > options.MaxExtractedCharacters
            ? new UnreadableDocument(string.Create(
                CultureInfo.InvariantCulture,
                $"The document has {characters:N0} characters of text; the limit is {options.MaxExtractedCharacters:N0}. Split it into smaller files."))
            : null;
    }

    /// <summary>Reads the whole stream, or returns <c>null</c> as soon as it is longer than the limit.</summary>
    private static async Task<byte[]?> ReadAtMostAsync(Stream content, int maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);

        using var buffer = new MemoryStream();
        var chunk = new byte[CopyBufferBytes];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static string FormatSize(int bytes) =>
        bytes >= 1024 * 1024
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024):0.#} MB")
            : string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB");
}
