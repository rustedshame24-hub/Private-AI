using System.Text.RegularExpressions;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application;

/// <summary>Whether a message asks what is remembered about the user, as a whole. "Kamu ingat namaku?" asks for one thing, and the model answers it.</summary>
internal static partial class NotesQuestion
{
    public static bool Is(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var line = NoteRules.OneLine(message);
        return AboutMe().IsMatch(line) || MyNotes().IsMatch(line);
    }

    private const string End = @"(?: (?:ya+|sih|dong|nggak|ngga|gak|ga|tidak))*[?.! ]*$";

    /// <summary>"Apa aja yang kamu ingat tentang aku?", "kamu tahu apa soal saya", "what do you remember about me".</summary>
    [GeneratedRegex(
        @"^(?:(?:apa|apaan)(?: (?:saja|aja|sih))* )?(?:yang |yg )?(?:kamu|km|kau|lu|lo|anda) (?:(?:masih|sudah|udah) )?(?:ingat|inget|tahu|tau|simpan|catat)(?: (?:apa|apaan))?(?: (?:saja|aja|sih))* (?:tentang|soal|mengenai) (?:aku|saya|sya|gue|gua|gw|diriku|diri saya)" + End
        + @"|^what do you (?:remember|know) about me[?.! ]*$",
        RegexOptions.IgnoreCase)]
    private static partial Regex AboutMe();

    /// <summary>"Apa aja catatanku?", "tampilkan ingatanmu tentang aku", "isi ingatanmu apa aja?".</summary>
    [GeneratedRegex(
        @"^(?:(?:apa|sebutkan|sebutin|tampilkan|tampilin|lihat|lihatkan|tunjukkan)(?: (?:saja|aja|isi|semua|daftar))* (?:catatanku|ingatanmu|ingatan kamu)(?: (?:tentang|soal) (?:aku|saya))?|(?:isi )?(?:catatanku|ingatanmu|ingatan kamu)(?: (?:tentang|soal) (?:aku|saya))? (?:isinya )?apa(?: (?:saja|aja))?)" + End,
        RegexOptions.IgnoreCase)]
    private static partial Regex MyNotes();
}
