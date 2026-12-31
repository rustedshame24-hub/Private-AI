using System.Text.RegularExpressions;

namespace PrivateAI.SharedKernel.Prompts;

/// <summary>A text of a prompt or a connector file with names in braces, "{nama}, kode {kode}", that are replaced by values.</summary>
public sealed partial class TextTemplate
{
    private TextTemplate(string text) => Text = text;

    public string Text { get; }

    /// <summary>The names in braces, in the order of the text.</summary>
    public IReadOnlyList<string> Names => [.. Placeholder().Matches(Text).Select(match => match.Groups["name"].Value)];

    /// <summary>The text as a template; <c>null</c> when it has a brace that does not belong to a name.</summary>
    public static TextTemplate? TryParse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return Placeholder().Replace(text, string.Empty).AsSpan().ContainsAny('{', '}') ? null : new TextTemplate(text);
    }

    public string Write(Func<string, string> value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return Placeholder().Replace(Text, match => value(match.Groups["name"].Value));
    }

    // A name, or a name of something of it: "{nama}", "{lastWeek.first}".
    [GeneratedRegex(@"\{(?<name>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)?)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
