using System.Text;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Puts the text around a chunk that was found back together, for the model to read. Chunks are small so that each is about
/// one thing, which is too little to answer from: "ganti setiap 4.000 jam" does not say of which machine. A passage never
/// crosses a heading or a page, and a chunk is in one passage only: that of the best hit near it.
/// </summary>
/// <param name="chunks">The chunks at <see cref="PlacesAround"/>.</param>
/// <param name="maxCharacters">Longest passage.</param>
internal sealed class PassageBuilder(IReadOnlyDictionary<ChunkPlace, TextChunk> chunks, int maxCharacters)
{
    /// <summary>Most chunks added on each side; with chunks of a few hundred characters the length ends it long before.</summary>
    private const int Reach = 8;

    private readonly HashSet<ChunkPlace> _used = [];

    /// <summary>Every place whose text may be needed for these hits.</summary>
    public static IReadOnlyCollection<ChunkPlace> PlacesAround(IEnumerable<KnowledgeIndexHit> hits) =>
    [
        .. hits
            .SelectMany(hit => Enumerable.Range(hit.Content.Index - Reach, (Reach * 2) + 1).Select(index => new ChunkPlace(hit.DocumentId, index)))
            .Where(place => place.Index >= 0)
            .Distinct(),
    ];

    /// <summary>Text with the headings it stands under above it.</summary>
    public static string BelowHeading(string? heading, string text) => heading is null ? text : $"{heading}\n\n{text}";

    /// <summary>The passage of a hit; call it for the best hit first. <c>null</c> when the hit is already in a better passage.</summary>
    public string? TextAround(KnowledgeIndexHit hit)
    {
        if (!_used.Add(new ChunkPlace(hit.DocumentId, hit.Content.Index)))
        {
            return null;
        }

        var text = new StringBuilder(hit.Content.Text);
        var (first, last) = (hit.Content, hit.Content);
        var (before, after) = (true, true);
        while (before || after)
        {
            // Before comes first: what a passage is about is more often said above it.
            if (before)
            {
                var previous = Neighbour(hit, first.Index - 1, text.Length + first.Separator.Length);
                before = previous is not null;
                if (previous is not null)
                {
                    text.Insert(0, first.Separator).Insert(0, previous.Text);
                    first = previous;
                }
            }

            if (after)
            {
                var next = Neighbour(hit, last.Index + 1, text.Length);
                after = next is not null;
                if (next is not null)
                {
                    text.Append(next.Separator).Append(next.Text);
                    last = next;
                }
            }
        }

        return BelowHeading(hit.Content.Heading, text.ToString());
    }

    /// <summary>The chunk at a position, when it belongs to the same section, is in no passage yet and still fits.</summary>
    private TextChunk? Neighbour(KnowledgeIndexHit hit, int index, int length)
    {
        var place = new ChunkPlace(hit.DocumentId, index);
        return chunks.TryGetValue(place, out var chunk)
            && chunk.Heading == hit.Content.Heading
            && chunk.PageNumber == hit.Content.PageNumber
            && length + chunk.Separator.Length + chunk.Text.Length <= maxCharacters
            && _used.Add(place)
                ? chunk
                : null;
    }
}
