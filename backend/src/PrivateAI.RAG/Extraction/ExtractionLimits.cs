namespace PrivateAI.RAG.Extraction;

/// <summary>Hard ceilings while reading files, so a small malicious file cannot exhaust memory.</summary>
internal static class ExtractionLimits
{
    /// <summary>
    /// Most text a reader collects. Equal to the highest value KnowledgeOptions.MaxExtractedCharacters
    /// accepts; the configured limit (2 million by default) is applied afterwards by the upload use case.
    /// </summary>
    public const int MaxCharacters = 20_000_000;

    /// <summary>Most data a .docx may unpack to (zip bomb protection). Real documents stay far below.</summary>
    public const long MaxUncompressedBytes = 200L * 1024 * 1024;
}
