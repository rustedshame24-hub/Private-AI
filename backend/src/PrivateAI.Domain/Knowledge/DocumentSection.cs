namespace PrivateAI.Domain.Knowledge;

/// <summary>
/// A piece of a document's extracted text. PDFs give one section per page, so answers can cite the
/// page; formats without pages (TXT, Markdown, DOCX) give sections without a page number.
/// </summary>
public sealed record DocumentSection
{
    public DocumentSection(int? pageNumber, string text)
    {
        if (pageNumber is { } page)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(page, 1, nameof(pageNumber));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        PageNumber = pageNumber;
        Text = text;
    }

    /// <summary>Page the text is on, starting at 1; <c>null</c> when the format has no pages.</summary>
    public int? PageNumber { get; }

    public string Text { get; }
}
