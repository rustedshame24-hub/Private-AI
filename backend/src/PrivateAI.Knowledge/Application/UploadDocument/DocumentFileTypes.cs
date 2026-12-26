using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application.UploadDocument;

/// <summary>Which file extensions the knowledge base accepts, and the format each one claims.</summary>
/// <remarks>The extension is only a claim: the extractor checks the bytes really are that format.</remarks>
internal static class DocumentFileTypes
{
    private static readonly Dictionary<string, DocumentKind> KindsByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = DocumentKind.Pdf,
        [".txt"] = DocumentKind.PlainText,
        [".md"] = DocumentKind.Markdown,
        [".markdown"] = DocumentKind.Markdown,
        [".docx"] = DocumentKind.Word,
    };

    public static string SupportedExtensions { get; } = string.Join(", ", KindsByExtension.Keys);

    public static bool TryGetKind(string fileName, out DocumentKind kind) =>
        KindsByExtension.TryGetValue(Path.GetExtension(fileName), out kind);

    /// <summary>The format of a file name that is already checked.</summary>
    /// <exception cref="ArgumentException">The extension is not supported: the check was skipped.</exception>
    public static DocumentKind KindOf(string fileName) =>
        TryGetKind(fileName, out var kind)
            ? kind
            : throw new ArgumentException("The file type is not supported.", nameof(fileName));
}
