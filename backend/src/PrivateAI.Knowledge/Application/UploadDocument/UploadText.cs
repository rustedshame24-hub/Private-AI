using System.Text;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application.UploadDocument;

/// <summary>Cleans untrusted names and text from uploads before they are stored.</summary>
internal static class UploadText
{
    private static readonly char[] PathSeparators = ['/', '\\'];

    /// <summary>
    /// Keeps only the last part of what the browser sent (some send a whole path), without control
    /// characters and surrounding spaces. The result is a label, never used as a path.
    /// </summary>
    public static string CleanFileName(string? fileName)
    {
        if (fileName is null)
        {
            return string.Empty;
        }

        var lastPart = fileName[(fileName.LastIndexOfAny(PathSeparators) + 1)..];
        return RemoveUnsafeCharacters(lastPart, keepLineBreaks: false).Trim();
    }

    /// <summary>
    /// Normalises line breaks to \n, removes characters PostgreSQL cannot store or that only confuse
    /// the model (control characters, broken surrogate pairs), and drops sections left blank.
    /// </summary>
    public static List<DocumentSection> CleanSections(IEnumerable<ExtractedSection> sections) =>
    [
        .. sections
            .Select(section => (section.PageNumber, Text: CleanText(section.Text)))
            .Where(section => section.Text.Length > 0)
            .Select(section => new DocumentSection(section.PageNumber, section.Text)),
    ];

    private static string CleanText(string text) =>
        RemoveUnsafeCharacters(text.ReplaceLineEndings("\n"), keepLineBreaks: true).Trim();

    private static string RemoveUnsafeCharacters(string text, bool keepLineBreaks)
    {
        var clean = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                clean.Append(c).Append(text[++i]);
            }
            else if (IsAllowed(c, keepLineBreaks))
            {
                clean.Append(c);
            }
        }

        return clean.ToString();
    }

    private static bool IsAllowed(char c, bool keepLineBreaks) =>
        !char.IsSurrogate(c) && (!char.IsControl(c) || (keepLineBreaks && c is '\n' or '\t'));
}
