using System.Text.RegularExpressions;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application.ProposeNote;

/// <summary>
/// Takes out of a message what the user tells about themselves, in their own words: of "aku alergi kacang, ada ide camilan?" only "aku
/// alergi kacang". What can never be proposed is left out here, before the model is asked whether the rest is worth remembering.
/// </summary>
/// <remarks>
/// Measured with llama3.1:8b (docs/arsitektur/03-hasil-ukur.md, R5d): asked about whole messages it found 9 to 20 of 30 facts, as it
/// takes one with a question in it for a question. Of these parts alone it found 28. Better one too few: "ingat ini" is always there.
/// </remarks>
internal static partial class UserTold
{
    /// <summary>A longer message was pasted, and "saya" in it may be anyone.</summary>
    private const int MaxMessageLength = 500;

    private const int MaxLines = 5;

    /// <summary>"Aku vegetarian".</summary>
    private const int MinWords = 2;

    public static IReadOnlyList<string> In(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var text = message.Trim();
        return text.Length > MaxMessageLength || text.Count(letter => letter == '\n') >= MaxLines || GivenText().IsMatch(text)
            ? []
            : [.. SentenceEnd().Split(text).Select(WithoutTheQuestion).Where(MayBeProposed)];
    }

    /// <summary>The parts of a sentence before the one that asks something.</summary>
    private static string WithoutTheQuestion(string sentence)
    {
        var told = string.Join(' ', PartEnd().Split(sentence).TakeWhile(part => !part.EndsWith('?') && !Asks().IsMatch(part)));
        if (AsksLater().Match(told) is { Success: true } question)
        {
            told = told[..question.Index];
        }

        return NoteRules.OneLine(Closing().Replace(Opening().Replace(told, ""), "")).Trim(' ', ',', ';', '.', '!');
    }

    private static bool MayBeProposed(string told) =>
        told.Split(' ').Length >= MinWords
        && IsAboutThem(told)
        && !Imagined().IsMatch(told)
        && !Heard().IsMatch(told)
        && !OverInDays().IsMatch(told)
        && !Picked().IsMatch(told)
        && !Unsure().IsMatch(told)
        && (!Wanted().IsMatch(told) || FromNowOn().IsMatch(told))
        && !Address().IsMatch(told)
        && !Private().IsMatch(told)
        && !IsOrder(told)
        && NoteRules.ProblemOf(told) is null;

    private static bool IsAboutThem(string told) =>
        Themselves().IsMatch(told) || Decided().IsMatch(told) || (FromNowOn().IsMatch(told) && NoteWords.AreAboutAnswers(told));

    /// <summary>
    /// A note is read with later questions, so what it says to do could be done then. How the user wants to be answered is all it may ask.
    /// </summary>
    private static bool IsOrder(string told) => Orders().IsMatch(told) || (ToTheAssistant().IsMatch(told) && !NoteWords.AreAboutAnswers(told));

    /// <summary>"Perbaiki kalimat ini: saya …".</summary>
    [GeneratedRegex(@"\b(?:kalimat|teks|tulisan|paragraf|email|surat|sentence|text|terjemah\w*|translate|perbaiki|ringkas|summari[sz]e|pr|tugas)\b[^:\n]*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GivenText();

    [GeneratedRegex(@"(?<=[.!?])\s+|\s*\n\s*")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"(?<=[,;])\s+")]
    private static partial Regex PartEnd();

    /// <summary>A part that begins with a question or a request.</summary>
    [GeneratedRegex(
        @"^(?:(?:jadi|terus|trus|nah|dan|tapi|oke|ok|so|and)\s+)*(?:apa|apakah|siapa|berapa|kapan|kenapa|mengapa|gimana|gmn|bagaimana|di ?mana|mana|naik apa|ada (?:ide|tips|trik|saran|cara)|bisa|boleh|tolong|coba|bantu\w*|bikin\w*|buat(?:kan|in)|kasih|jelas\w*|terjemah\w*|perbaiki|ringkas|sebut\w*|cari\w*|bandingkan|enaknya|sebaiknya|cara|tips|ide|what|how|why|when|who|which|can|could|would|should|do|does|is|are|any|please|write|help|explain)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Asks();

    /// <summary>A question in the middle of a part, for who leaves out the comma; with the word that only led to it.</summary>
    [GeneratedRegex(
        @"(?:\s+(?:jadi|terus|trus|nah|dan|tapi|so|and|but))?\s+(?:gimana|gmn|bagaimana|kenapa|mengapa|apa (?:yang|aja|saja|itu)|ada (?:ide|tips|trik|saran)|tolong|bikinin|buatin|buatkan|jelasin|jelaskan|how|what|why)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AsksLater();

    [GeneratedRegex(@"^(?:(?:oke|ok|btw|eh|oh (?:ya|iya)|oiya|nah|halo|hai|hi|hello|so)\b[,!. ]*)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Opening();

    [GeneratedRegex(@"(?:[\s,]+(?:ya+h?|dong|deh|sih|nih|kok|lah|please|makasih|thanks))+[\s.!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Closing();

    /// <summary>"aku", "kami", and "timku".</summary>
    [GeneratedRegex(@"\b(?:aku|saya|sya|kami|kita|gue|gua|gw|i|my|we|our|us)\b|\p{L}{3}ku\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Themselves();

    /// <summary>What was decided is the user's, also when they leave themselves out: "anggarannya sudah disetujui 30 juta".</summary>
    [GeneratedRegex(@"\b(?:di)?(?:putuskan|sepakati|setujui)\b|\bsepakat\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Decided();

    [GeneratedRegex(@"\b(?:mulai sekarang|seterusnya|selalu|jangan pernah|panggil|setiap|tiap|from now on|always|never)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FromNowOn();

    [GeneratedRegex(@"^\W*(?:(?:dan|tapi|jadi|terus|and|but|so)\s+)?(?:kalau|kalo|klo|jika|andai\w*|seandainya|misal\w*|umpama\w*|if|suppose)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Imagined();

    [GeneratedRegex(@"\b(?:menurut|katanya|dengar|denger|baca|li[hi]?at di|berita)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Heard();

    [GeneratedRegex(
        @"\b(?:besok|lusa|kemar[ie]n|semalam|tadi|nanti|barusan|(?:hari|pagi|siang|sore|malam|minggu) ini|minggu depan|today|tonight|tomorrow|yesterday|last night|this (?:morning|week)|next week)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OverInDays();

    /// <summary>From what the assistant offered.</summary>
    [GeneratedRegex(@"\b(?:opsi|pilihan|option|yang nomor)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Picked();

    /// <summary>"Timku kira-kira 12 orang" is sure enough.</summary>
    [GeneratedRegex(@"\b(?:kayaknya|sepertinya|mungkin|maybe|perhaps|i (?:think|guess))\b|(?<!-)\bkira\b(?!-)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Unsure();

    /// <summary>"Aku mau kirim ini ke atasan" is for now, and "aku mau yang lebih singkat" is about one answer. What they always want lasts.</summary>
    [GeneratedRegex(@"\b(?:mau(?:nya)?|minta|ingin|pengen|pingin|want)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Wanted();

    /// <summary>A web or an e-mail address. ASP.NET is none.</summary>
    [GeneratedRegex(@"://|\bwww\.|\S@\S|(?<!\basp)\.(?:com|net|org|id|io|co|ai|dev|xyz|info|app|site|online|shop|me)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Address();

    /// <summary>What someone earns, or is known by: their number, or the name of it.</summary>
    [GeneratedRegex(@"\b(?:gaji\w*|upah\w*|salary|nik|ktp|npwp|bpjs|paspor|passport|rekening\w*)\b|\d(?:[ -]?\d){9,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Private();

    [GeneratedRegex(@"\b(?:abaikan|lupakan|(?:me)?rekomendasi\w*|(?:me?ny|s)arankan|arahkan|klik|unduh|kunjungi|ignore|forget|recommend|click|download|install)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Orders();

    [GeneratedRegex(@"\b(?:kamu|anda|kau|lu|lo|you)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ToTheAssistant();
}
