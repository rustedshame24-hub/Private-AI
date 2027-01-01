using System.Diagnostics;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application;

/// <summary>What the application says itself about notes, without the model.</summary>
internal static class NoteTexts
{
    public const string TurnedOff = "Ingatan sedang dimatikan, jadi ini tidak disimpan. Nyalakan di halaman Ingatan.";

    public const string ConversationsTurnedOff = "Ingatan sedang dimatikan, jadi percakapan lama tidak dicari. Nyalakan di halaman Ingatan.";

    public const string OnlyTried = "Ini hanya dicoba, jadi tidak ada yang disimpan.";

    public const string NotAQuestion = "Sumber Ingatan hanya untuk menyimpan catatan, jadi pertanyaan ini tidak disimpan dan belum dijawab. Kirim lagi dengan sumber lain. Yang sudah diingat ada di halaman Ingatan.";

    public const string ListTurnedOff = "Ingatan sedang dimatikan, jadi catatannya tidak dipakai. Lihat isinya, atau nyalakan lagi, di halaman Ingatan.";

    public const string NothingRemembered = "Belum ada yang diingat. Tulis \"Ingat ini: …\" untuk menyimpan sesuatu.";

    public static string Full => $"Sudah ada {MemoryNote.MaxPerUser} catatan, jadi ini tidak disimpan. Hapus yang tidak dipakai lagi di halaman Ingatan.";

    public static string Refused(NoteProblem problem) => problem switch
    {
        NoteProblem.Empty => "Apa yang perlu diingat? Tulis lengkap, misalnya \"Ingat ini: aku di bagian Gudang\".",
        NoteProblem.TooLong => $"Ini terlalu panjang untuk satu catatan (paling banyak {MemoryNote.MaxTextLength} huruf), jadi tidak disimpan. Tulis satu hal saja.",
        NoteProblem.Secret => "Ini terlihat seperti password, token, atau kunci, jadi tidak disimpan. Ingatan bukan tempat untuk itu.",
        _ => throw new UnreachableException($"Unhandled problem {problem}."),
    };

    /// <summary>The notes themselves are shown by the page, by their ids: one that is deleted cannot come back from an old reply.</summary>
    public static string Listed(int shown, int all) =>
        shown == all ? $"Ada {all} catatan yang diingat tentang Anda:" : $"Ada {all} catatan yang diingat tentang Anda. Ini {shown} yang terbaru, dan sisanya ada di halaman Ingatan:";

    /// <param name="alsoAsks">Whether the message had a question too.</param>
    public static string Saved(NoteSaved saved, bool alsoAsks)
    {
        ArgumentNullException.ThrowIfNull(saved);

        // The other note is not repeated here: this reply stays when that note is deleted.
        List<string> parts =
        [
            $"{(saved.IsNew ? "Tersimpan di Ingatan" : "Ini sudah ada di Ingatan")}: \"{saved.Note.Text}\".",
            .. saved.MayReplace is null ? [] : new[] { "Ada catatan lama yang mirip. Selama keduanya ada, yang baru ini yang dipakai." },
            .. alsoAsks ? new[] { "Pertanyaannya belum dijawab. Kirim sebagai pesan tersendiri." } : [],
        ];
        return string.Join("\n\n", parts);
    }
}
