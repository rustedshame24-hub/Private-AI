using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application;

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
}
