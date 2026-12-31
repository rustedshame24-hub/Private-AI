using System.Globalization;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>The prompts of the sources that come with the chat, from the module's folder Prompts.</summary>
internal static class SourcePrompts
{
    private const string NumberEnd = ". ";

    public static PromptFile Chat { get; } = ChatPrompts.Named("chat.md");

    public static PromptFile Documents { get; } = ChatPrompts.Named("documents.md");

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
