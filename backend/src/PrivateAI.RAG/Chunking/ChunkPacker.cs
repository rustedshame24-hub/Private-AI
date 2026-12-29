using System.Text;
using PrivateAI.Knowledge.Application;

namespace PrivateAI.RAG.Chunking;

/// <summary>
/// Packs the pieces of one section (a PDF page, or a whole file) into chunks. A chunk ends at a heading, before a paragraph
/// when it is long enough already, and wherever the next piece no longer fits. Chunks do not repeat text: the headings are
/// kept next to them, and whoever needs the text around one reads its neighbours.
/// </summary>
internal sealed class ChunkPacker(TextChunkerOptions options, int? pageNumber, List<TextChunk> output)
{
    private readonly HeadingPath _headings = new();
    private readonly StringBuilder _text = new();
    private string _separator = TextPiece.ParagraphBreak;

    public void Add(TextPiece piece)
    {
        if (piece.IsHeading)
        {
            Emit();
            if (_headings.Enter(piece.Text) is { } withoutText)
            {
                Emit(heading: null, withoutText);
            }

            return;
        }

        if (_text.Length > 0 && (IsEnoughBefore(piece) || !Fits(piece)))
        {
            Emit();
        }

        if (_text.Length == 0)
        {
            _separator = piece.Separator;
        }
        else
        {
            _text.Append(piece.Separator);
        }

        _text.Append(piece.Text);
    }

    /// <summary>Emits what is left at the end of the section; chunks never cross sections (pages).</summary>
    public void Finish()
    {
        Emit();
        if (_headings.Leave() is { } withoutText)
        {
            Emit(heading: null, withoutText);
        }
    }

    private bool IsEnoughBefore(TextPiece piece) => piece.Separator == TextPiece.ParagraphBreak && _text.Length >= options.EnoughCharacters;

    private bool Fits(TextPiece piece) => _text.Length + piece.Separator.Length + piece.Text.Length <= options.MaxChunkCharacters;

    private void Emit()
    {
        if (_text.Length > 0)
        {
            Emit(_headings.UseCurrent(), _text.ToString());
            _text.Clear();
        }
    }

    private void Emit(string? heading, string text)
    {
        output.Add(new TextChunk(output.Count, pageNumber, heading, _separator, text));
        _separator = TextPiece.ParagraphBreak;
    }
}
