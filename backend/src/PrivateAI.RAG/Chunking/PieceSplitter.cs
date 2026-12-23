using System.Text.RegularExpressions;

namespace PrivateAI.RAG.Chunking;

/// <summary>
/// Breaks text into pieces no longer than the chunk size, cutting at the most natural place
/// available: blank lines first, then line ends and sentence ends, and only as a last resort in the
/// middle of a word.
/// </summary>
internal static partial class PieceSplitter
{
    /// <summary>Longer "headings" are treated as text: a real heading is a short title.</summary>
    private const int MaxHeadingLength = 200;

    public static List<TextPiece> Split(string text, bool markdown, int maxLength)
    {
        var pieces = new List<TextPiece>();
        var paragraph = new List<string>();
        var inCodeBlock = false;

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd();
            if (markdown && CodeFenceRegex().IsMatch(line))
            {
                inCodeBlock = !inCodeBlock;
                paragraph.Add(line);
            }
            else if (inCodeBlock)
            {
                // Code stays together, blank lines included, and "# comment" is not a heading.
                paragraph.Add(line);
            }
            else if (line.Length == 0)
            {
                AddParagraph(paragraph, pieces, maxLength);
            }
            else if (markdown && line.Length <= MaxHeadingLength && HeadingRegex().IsMatch(line))
            {
                AddParagraph(paragraph, pieces, maxLength);
                pieces.Add(new TextPiece(line.Trim(), TextPiece.ParagraphBreak, IsHeading: true));
            }
            else
            {
                paragraph.Add(line);
            }
        }

        AddParagraph(paragraph, pieces, maxLength);
        return pieces;
    }

    private static void AddParagraph(List<string> lines, List<TextPiece> pieces, int maxLength)
    {
        var paragraph = string.Join('\n', lines).Trim('\n');
        lines.Clear();
        if (paragraph.Length == 0)
        {
            return;
        }

        if (paragraph.Length <= maxLength)
        {
            pieces.Add(new TextPiece(paragraph, TextPiece.ParagraphBreak));
            return;
        }

        var separator = TextPiece.ParagraphBreak;
        var start = 0;
        foreach (Match boundary in SentenceOrLineEndRegex().Matches(paragraph))
        {
            AddSentence(paragraph[start..boundary.Index], separator, pieces, maxLength);
            separator = boundary.Value.Contains('\n', StringComparison.Ordinal) ? "\n" : " ";
            start = boundary.Index + boundary.Length;
        }

        AddSentence(paragraph[start..], separator, pieces, maxLength);
    }

    private static void AddSentence(string sentence, string separator, List<TextPiece> pieces, int maxLength)
    {
        var rest = sentence;
        while (rest.Length > maxLength)
        {
            var space = rest.LastIndexOf(' ', maxLength);
            var cut = space > 0 ? space : AvoidSplittingSurrogates(rest, maxLength);
            pieces.Add(new TextPiece(rest[..cut], separator));

            rest = space > 0 ? rest[(cut + 1)..].TrimStart(' ') : rest[cut..];
            separator = space > 0 ? " " : string.Empty;
        }

        if (rest.Length > 0)
        {
            pieces.Add(new TextPiece(rest, separator));
        }
    }

    /// <summary>Moves a cut one character back when it would separate the two halves of an emoji.</summary>
    private static int AvoidSplittingSurrogates(string text, int cut) =>
        char.IsHighSurrogate(text[cut - 1]) ? cut - 1 : cut;

    [GeneratedRegex(@"^ {0,3}(```|~~~)")]
    private static partial Regex CodeFenceRegex();

    [GeneratedRegex(@"^ {0,3}#{1,6}[ \t]+\S")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"(?<=[.!?])[ \t]+|[ \t]*\n")]
    private static partial Regex SentenceOrLineEndRegex();
}
