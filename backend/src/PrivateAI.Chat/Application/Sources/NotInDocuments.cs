namespace PrivateAI.Chat.Application.Sources;

/// <summary>
/// What the application says itself when no document answers the question. The model was only told to say it, and could still answer
/// from its own knowledge or from an earlier reply.
/// </summary>
internal static class NotInDocuments
{
    private const string TryAgain = "atau unggah dokumennya di halaman Pengetahuan.";

    /// <param name="missingCodes">The codes no document mentions; empty when nothing was similar enough.</param>
    public static string Say(IReadOnlyList<string> missingCodes)
    {
        ArgumentNullException.ThrowIfNull(missingCodes);

        return missingCodes.Count == 0
            ? $"Informasi ini tidak ditemukan di dokumen. Coba tanyakan dengan kata lain, {TryAgain}"
            : $"{Listed(missingCodes)} tidak ditemukan di dokumen mana pun. Periksa lagi kodenya, {TryAgain}";
    }

    /// <summary>The sentence above a reply from plain chat, which was not asked to look anything up.</summary>
    public static string SayBeforeChat(IReadOnlyList<string> missingCodes) => $"{Listed(missingCodes)} tidak ditemukan di dokumen perusahaan.";

    /// <summary>"M-15", "M-15 dan M-16", "M-15, M-16 dan M-17".</summary>
    private static string Listed(IReadOnlyList<string> codes) =>
        codes.Count == 1 ? codes[0] : $"{string.Join(", ", codes.SkipLast(1))} dan {codes[^1]}";
}
