using System.Text;
using PrivateAI.Application.Knowledge;

namespace PrivateAI.RAG.Chunking;

/// <summary>
/// Packs the pieces of one section (a PDF page, or a whole file) into chunks: as many pieces as fit,
/// then a new chunk that repeats the last sentences (overlap) and, in Markdown, the current heading.
/// </summary>
internal sealed class ChunkPacker(int maxLength, int overlapLength, int? pageNumber, List<TextChunk> output)
{
    private readonly List<TextPiece> _current = [];
    private TextPiece? _heading;

    /// <summary>False while the current chunk only holds text already emitted (heading and overlap).</summary>
    private bool _hasNewText;

    public void Add(TextPiece piece)
    {
        if (piece.IsHeading)
        {
            // A heading opens a new section: never glue it to the end of the previous section's text.
            if (_current.Exists(current => !current.IsHeading) || (_current.Count > 0 && !Fits(_current, piece)))
            {
                Emit();
                _current.Clear();
            }

            _heading = piece;
        }
        else if (_current.Count > 0 && !Fits(_current, piece))
        {
            StartNextChunk(piece);
        }

        _current.Add(piece);
        _hasNewText = true;
    }

    /// <summary>Emits what is left at the end of the section; chunks never cross sections (pages).</summary>
    public void Finish() => Emit();

    private void StartNextChunk(TextPiece next)
    {
        var overlap = TrailingOverlap();
        Emit();
        _current.Clear();

        // Keep as much context as fits next to the new piece: drop the oldest overlap first, the heading last.
        while (overlap.Count > 0 && !Fits(WithHeading(overlap), next))
        {
            overlap.RemoveAt(0);
        }

        _current.AddRange(Fits(WithHeading(overlap), next) ? WithHeading(overlap) : overlap);
        _hasNewText = false;
    }

    /// <summary>The last whole pieces of the current chunk that together fit in the overlap budget.</summary>
    private List<TextPiece> TrailingOverlap()
    {
        var overlap = new List<TextPiece>();
        for (var i = _current.Count - 1; i >= 0 && !_current[i].IsHeading; i--)
        {
            List<TextPiece> candidate = [_current[i], .. overlap];
            if (Join(candidate).Length > overlapLength)
            {
                break;
            }

            overlap = candidate;
        }

        return overlap;
    }

    private List<TextPiece> WithHeading(List<TextPiece> overlap) =>
        _heading is { } heading ? [heading, .. overlap] : overlap;

    private bool Fits(List<TextPiece> pieces, TextPiece next) => Join([.. pieces, next]).Length <= maxLength;

    private void Emit()
    {
        if (_hasNewText)
        {
            output.Add(new TextChunk(output.Count, pageNumber, Join(_current).Trim()));
            _hasNewText = false;
        }
    }

    private static string Join(List<TextPiece> pieces)
    {
        var text = new StringBuilder();
        for (var i = 0; i < pieces.Count; i++)
        {
            if (i > 0)
            {
                // Text after a heading always starts on its own paragraph, even if it was cut mid-paragraph.
                text.Append(pieces[i - 1].IsHeading ? TextPiece.ParagraphBreak : pieces[i].Separator);
            }

            text.Append(pieces[i].Text);
        }

        return text.ToString();
    }
}
