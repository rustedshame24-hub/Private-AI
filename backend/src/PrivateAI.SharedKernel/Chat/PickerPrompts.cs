using System.Globalization;
using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.SharedKernel.Chat;

/// <summary>Reads what a source tells the answer source picker from the source's prompt file.</summary>
public static class PickerPrompts
{
    private const string NumberEnd = ". ";

    /// <summary>
    /// The lines of a part for the answer source picker, such as "60. Thanks and greetings are always biasa.": each with its
    /// place among the lines of all sources.
    /// </summary>
    public static IReadOnlyList<PickerLine> PickerLines(this PromptFile file, string part)
    {
        ArgumentNullException.ThrowIfNull(file);

        return [.. file[part].Split('\n').Select(Line)];

        static PickerLine Line(string line)
        {
            var end = line.IndexOf(NumberEnd, StringComparison.Ordinal);
            return new PickerLine(int.Parse(line.AsSpan(0, end), NumberStyles.None, CultureInfo.InvariantCulture), line[(end + NumberEnd.Length)..]);
        }
    }
}
