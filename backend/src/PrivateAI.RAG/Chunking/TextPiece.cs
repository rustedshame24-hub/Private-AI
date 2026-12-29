namespace PrivateAI.RAG.Chunking;

/// <summary>
/// The smallest unit the chunker moves around: a paragraph, a Markdown heading, a sentence of a long
/// paragraph, or a hard-cut part of a very long sentence.
/// </summary>
/// <param name="Text">The piece's text.</param>
/// <param name="Separator">What stood between this piece and the previous one in the original text
/// ("\n\n", "\n", " " or "" for a cut inside a word), so joining pieces restores the text.</param>
/// <param name="IsHeading">A Markdown heading: it ends the chunk before it and names the ones after it.</param>
internal readonly record struct TextPiece(string Text, string Separator, bool IsHeading = false)
{
    public const string ParagraphBreak = "\n\n";
}
