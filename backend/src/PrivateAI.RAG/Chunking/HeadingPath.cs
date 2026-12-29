namespace PrivateAI.RAG.Chunking;

/// <summary>
/// The Markdown headings the reader is under: "SOP pabrik › Mold › Ganti". A heading with nothing below it is handed back
/// when it is left, so that its words are not lost.
/// </summary>
internal sealed class HeadingPath
{
    private const string Separator = " › ";

    private readonly List<(int Level, string Text)> _path = [];

    /// <summary>Whether text or another heading stands below the last heading.</summary>
    private bool _isUsed = true;

    /// <param name="line">The heading as written: "## Mold ##".</param>
    /// <returns>The previous heading when nothing stood below it; otherwise <c>null</c>.</returns>
    public string? Enter(string line)
    {
        var level = line.TakeWhile(character => character == '#').Count();
        var isBelow = _path.Count > 0 && level > _path[^1].Level;
        var withoutText = isBelow ? null : Leave();
        _path.RemoveAll(heading => heading.Level >= level);
        _path.Add((level, line.Trim('#').Trim()));
        _isUsed = false;
        return withoutText;
    }

    /// <returns>The last heading, with those above it, when nothing stood below it; otherwise <c>null</c>.</returns>
    public string? Leave() => _isUsed ? null : Joined;

    /// <summary>The path for a chunk of text; <c>null</c> without headings.</summary>
    public string? UseCurrent()
    {
        _isUsed = true;
        return _path.Count == 0 ? null : Joined;
    }

    private string Joined => string.Join(Separator, _path.Select(heading => heading.Text));
}
