using System.Globalization;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.RAG.Chunking;

/// <summary>
/// Splits a document into overlapping chunks of at most <see cref="TextChunkerOptions.MaxChunkCharacters"/>,
/// cutting at paragraph, line or sentence boundaries. Pages stay separate so every chunk cites one page;
/// Markdown headings start new chunks and are repeated in later chunks of their section.
/// </summary>
internal sealed class TextChunker(TextChunkerOptions options) : ITextChunker
{
    /// <summary>Raise it when the same text and sizes would give other chunks, so that the index is built again.</summary>
    private const int RulesVersion = 1;

    public string Rules { get; } = string.Create(
        CultureInfo.InvariantCulture, $"v{RulesVersion}, {options.MaxChunkCharacters} characters, overlap {options.OverlapCharacters}");

    public IReadOnlyList<TextChunk> Split(DocumentKind kind, IReadOnlyList<DocumentSection> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);

        var markdown = kind == DocumentKind.Markdown;
        var chunks = new List<TextChunk>();
        foreach (var section in sections)
        {
            var packer = new ChunkPacker(options.MaxChunkCharacters, options.OverlapCharacters, section.PageNumber, chunks);
            foreach (var piece in PieceSplitter.Split(section.Text, markdown, options.MaxChunkCharacters))
            {
                packer.Add(piece);
            }

            packer.Finish();
        }

        return chunks;
    }
}
