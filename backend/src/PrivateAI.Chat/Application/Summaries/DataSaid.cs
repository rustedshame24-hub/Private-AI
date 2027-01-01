using System.Text.RegularExpressions;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application.Summaries;

/// <summary>
/// The numbers, codes and names that only answers of systems and documents said so far. A plain answer may repeat them, as the
/// model saw them in the history: "buatkan pesan untuk mereka".
/// </summary>
/// <remarks>
/// A piece of an answer too many is left out of a summary sooner than one too few: a table of numbers soon has one the answer also
/// needs for something else. What is lost is a detail of a summary; the message itself stays.
/// </remarks>
internal sealed partial class DataSaid
{
    /// <summary>Written with a capital in the middle of a sentence, and no data.</summary>
    private static readonly HashSet<string> Capitalised = new(StringComparer.OrdinalIgnoreCase)
    {
        "Anda", "Bapak", "Ibu", "Pak", "Bu", "Indonesia",
        "Senin", "Selasa", "Rabu", "Kamis", "Jumat", "Sabtu", "Minggu",
        "Januari", "Februari", "Maret", "April", "Mei", "Juni", "Juli", "Agustus", "September", "Oktober", "November", "Desember",
    };

    private readonly HashSet<decimal> _ownNumbers;
    private readonly HashSet<string> _ownWords;
    private readonly string _ownText;
    private readonly HashSet<decimal> _numbers = [];
    private readonly HashSet<string> _codes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly HashSet<string> _firstWords = new(StringComparer.Ordinal);

    /// <param name="ownWords">What the user wrote in the whole conversation: that is theirs, whoever repeats it.</param>
    public DataSaid(IReadOnlyCollection<string> ownWords)
    {
        _ownNumbers = [.. ownWords.SelectMany(NumbersInText.Read).SelectMany(number => number.Values)];
        _ownWords = new HashSet<string>(ownWords.SelectMany(text => Word().Matches(text).Select(word => word.Value)), StringComparer.OrdinalIgnoreCase);
        _ownText = string.Join(' ', ownWords.Select(SummaryCheck.Squashed));
    }

    /// <summary>For the answers of one conversation, which are added as they are read.</summary>
    public static DataSaid In(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);

        return new DataSaid(
        [
            .. conversation.Messages
                .Where(message => message.Role == MessageRole.User)
                .SelectMany(message => new[] { message.Content, message.Question })
                .Distinct(),
        ]);
    }

    /// <summary>Adds what an answer of a system or a document says.</summary>
    public void Add(string answer)
    {
        _numbers.UnionWith(Numbers(answer));
        _codes.UnionWith(Codes(answer));
        foreach (var (name, isFirst) in Names(answer))
        {
            (isFirst ? _firstWords : _names).Add(name);
        }
    }

    /// <summary>A plain answer without the sentences and lines that repeat any of it; blank when nothing is left.</summary>
    public string Without(string answer) => string.Join(' ', Piece().Split(answer).Select(piece => piece.Trim()).Where(piece => piece.Length > 0 && !Repeats(piece)));

    private bool Repeats(string piece) =>
        Numbers(piece).Any(_numbers.Contains)
        || Codes(piece).Any(_codes.Contains)
        // The first word of a sentence has a capital anyway, so it only counts when it has one in the middle of the other text.
        || Names(piece).Any(name => _names.Contains(name.Name) || (!name.IsFirst && _firstWords.Contains(name.Name)));

    private IEnumerable<decimal> Numbers(string text) =>
        NumbersInText.Read(ListNumber().Replace(text, ""))
            .Where(number => !number.IsLoose && !number.Values.Any(_ownNumbers.Contains))
            .SelectMany(number => number.Values);

    private IEnumerable<string> Codes(string text) =>
        SummaryCheck.Code().Matches(text)
            .Select(code => SummaryCheck.Squashed(code.Value))
            .Where(code => !_ownText.Contains(code, StringComparison.Ordinal));

    private IEnumerable<(string Name, bool IsFirst)> Names(string text) =>
        Name().Matches(text)
            .Where(name => !Capitalised.Contains(name.Value) && !_ownWords.Contains(name.Value))
            .Select(name => (name.Value, IsFirst(text, name.Index)));

    /// <summary>Whether a word begins a sentence, a line, or a point of a list. A cell of a table is none of these.</summary>
    private static bool IsFirst(string text, int index)
    {
        var before = index - 1;
        while (before >= 0 && text[before] is ' ' or '\t' or '*' or '-' or '#' or '>' or '"' or '(')
        {
            before--;
        }

        return before < 0 || text[before] is '\n' or '\r' or '.' or '!' or '?' or ':';
    }

    /// <summary>After a sentence or a line.</summary>
    [GeneratedRegex(@"(?<=[.!?])\s+|[\r\n]+")]
    private static partial Regex Piece();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\b\p{Lu}\p{L}+\b")]
    private static partial Regex Name();

    [GeneratedRegex(@"^[ \t*-]*[0-9]{1,2}[.)](?=\s|$)", RegexOptions.Multiline)]
    private static partial Regex ListNumber();
}
