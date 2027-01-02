using System.Text;
using System.Text.RegularExpressions;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>
/// Takes the tables a model typed out of a reply about a system's data: it leaves rows out and mixes them up, and the user is shown
/// every row in a table the code filled in. Nothing else of the text is changed.
/// </summary>
/// <remarks>
/// A table is a line of dashes and bars below its heading. Most models start every row with a bar, and such a line is held back from
/// its first character, so no part of a table is ever seen. Where they do not, the heading is held from its first bar: its first word is
/// seen until the reply is complete, as holding back every line would show the reply line by line.
/// </remarks>
internal sealed partial class TypedTables
{
    private const char Bar = '|';
    private const string Fence = "```";

    private readonly StringBuilder _written = new();
    private int _shown;

    /// <summary>The next piece of the reply, without what is or may become a table.</summary>
    public string Pass(string piece)
    {
        _written.Append(piece);
        return Rest(isComplete: false);
    }

    /// <summary>What was still held back at the end of the reply and is no table.</summary>
    public string Rest() => Rest(isComplete: true);

    /// <summary>The whole text without tables, and without the empty lines they leave; the same text when it has none.</summary>
    public static string Without(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var kept = Kept(text.ReplaceLineEndings("\n"), isComplete: true, isStreamed: false, out var hadTable);
        return hadTable ? EmptyLines().Replace(kept, "\n\n").Trim() : text;
    }

    private string Rest(bool isComplete)
    {
        var kept = Kept(_written.ToString(), isComplete, isStreamed: true, out _);
        var rest = kept[_shown..];
        _shown = kept.Length;
        return rest;
    }

    /// <summary>The text up to where it is certain what it is; all of it when it is complete.</summary>
    /// <param name="isStreamed">Whether what was certain before stays, as the user has already seen it.</param>
    private static string Kept(string text, bool isComplete, bool isStreamed, out bool hadTable)
    {
        hadTable = false;
        var kept = new StringBuilder(text.Length);
        var lines = text.Split('\n');
        var (inTable, inFenceOfTable) = (false, false);
        for (var index = 0; index < lines.Length; index++)
        {
            var (line, isLast) = (lines[index], index == lines.Length - 1);
            if (isLast && !isComplete)
            {
                kept.Append(inTable || inFenceOfTable ? string.Empty : Certain(line));
                break;
            }

            if (IsRow(line) || (inTable && line.Contains(Bar, StringComparison.Ordinal)) || (inFenceOfTable && !IsFence(line)))
            {
                (inTable, hadTable) = (true, true);
                continue;
            }

            if (inFenceOfTable)
            {
                (inTable, inFenceOfTable) = (false, false);
                continue;
            }

            // What the next line is says whether this one is a heading, or the fence around a table.
            if (IsFence(line) || line.Contains(Bar, StringComparison.Ordinal))
            {
                var next = index + 1 < lines.Length ? lines[index + 1] : string.Empty;
                if (!isComplete && index + 1 >= lines.Length - 1 && Certain(next).Length == 0)
                {
                    kept.Append(Certain(line));
                    break;
                }

                if (IsFence(line) ? IsRow(next) : IsLineOfDashes(next))
                {
                    (inTable, inFenceOfTable, hadTable) = (true, IsFence(line), true);
                    kept.Append(isStreamed && Certain(line) is { Length: > 0 } seen ? $"{seen}\n" : string.Empty);
                    continue;
                }
            }

            inTable = false;
            kept.Append(line);
            if (!isLast)
            {
                kept.Append('\n');
            }
        }

        return kept.ToString();
    }

    /// <summary>The part of an unfinished line that is no table, whatever comes after it.</summary>
    private static string Certain(string line)
    {
        var start = line.TrimStart();
        if (start.Length == 0 || start.All(letter => letter is Bar or '-' or ':' or ' ' or '\t' or '\r') || start.StartsWith('`') && Fence.StartsWith(start[..Math.Min(start.Length, Fence.Length)], StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var bar = line.IndexOf(Bar, StringComparison.Ordinal);
        return bar < 0 ? line : start[0] == Bar ? string.Empty : line[..bar];
    }

    private static bool IsRow(string line) => line.TrimStart().StartsWith(Bar) || IsLineOfDashes(line);

    private static bool IsFence(string line) => line.TrimStart().StartsWith(Fence, StringComparison.Ordinal);

    private static bool IsLineOfDashes(string line) => line.Contains(Bar, StringComparison.Ordinal) && LineOfDashes().IsMatch(line);

    [GeneratedRegex(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$")]
    private static partial Regex LineOfDashes();

    [GeneratedRegex(@"\n\s*\n\s*\n")]
    private static partial Regex EmptyLines();
}
