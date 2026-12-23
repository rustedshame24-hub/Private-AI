using System.Globalization;
using System.Security.Cryptography;
using PrivateAI.Domain.Knowledge;

namespace PrivateAI.Application.Knowledge;

/// <summary>
/// Use case "the user uploads a document": check the file, extract and clean its text, store it, and
/// hand it to background processing. Cheap checks run first, so a bad request never reads the file.
/// </summary>
public sealed class UploadDocumentHandler(
    IKnowledgeDocumentRepository repository,
    IDocumentTextExtractor extractor,
    IDocumentProcessingScheduler scheduler,
    KnowledgeOptions options,
    TimeProvider timeProvider)
{
    private const string FileField = "file";
    private const int CopyBufferBytes = 81_920;

    public async Task<UploadDocumentOutcome> UploadAsync(UploadDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var fileName = UploadText.CleanFileName(command.FileName);
        if (ValidateFileName(fileName, out var kind) is { } invalidName)
        {
            return invalidName;
        }

        var content = await ReadAtMostAsync(command.Content, options.MaxUploadBytes, cancellationToken);
        if (content is null)
        {
            return new InvalidUpload(FileField, $"File must be at most {FormatSize(options.MaxUploadBytes)}.");
        }

        if (content.Length == 0)
        {
            return new InvalidUpload(FileField, "File is empty.");
        }

        var contentHash = Convert.ToHexStringLower(SHA256.HashData(content));
        if (await repository.FindByContentHashAsync(contentHash, cancellationToken) is { } existing)
        {
            return new DuplicateDocument(existing);
        }

        using var stream = new MemoryStream(content, writable: false);
        var extraction = await extractor.ExtractAsync(kind, stream, cancellationToken);
        if (ReadSections(extraction, out var sections) is { } unreadable)
        {
            return unreadable;
        }

        var document = KnowledgeDocument.Upload(
            fileName, kind, content.Length, contentHash, sections, timeProvider.GetUtcNow());
        repository.Add(document);
        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateKnowledgeDocumentException)
        {
            // A parallel upload of the same file won the race; report it like any other duplicate.
            var winner = await repository.FindByContentHashAsync(contentHash, cancellationToken)
                ?? throw new InvalidOperationException($"Duplicate of {contentHash} reported but not found.");
            return new DuplicateDocument(winner);
        }

        scheduler.Schedule(document.Id);
        return new DocumentAccepted(KnowledgeDocumentSummary.From(document));
    }

    private static InvalidUpload? ValidateFileName(string fileName, out DocumentKind kind)
    {
        kind = default;
        if (fileName.Length == 0)
        {
            return new InvalidUpload(FileField, "File name is missing.");
        }

        if (fileName.Length > KnowledgeDocument.MaxFileNameLength)
        {
            return new InvalidUpload(
                FileField, $"File name must be at most {KnowledgeDocument.MaxFileNameLength} characters.");
        }

        return DocumentFileTypes.TryGetKind(fileName, out kind)
            ? null
            : new InvalidUpload(FileField, $"File type is not supported. Upload one of: {DocumentFileTypes.SupportedExtensions}.");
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
