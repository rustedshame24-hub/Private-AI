using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>The checks for texts that every part of a REST connector file has, and how such a text is taken over.</summary>
internal static class RestFileText
{
    /// <summary>Checks a text with names in braces; a missing text is refused too.</summary>
    public static void CheckTemplate(string path, string? text, string what, IReadOnlyList<string> names, Action<string, string> refuse)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            refuse(path, $"is required: {what}.");
        }
        else if (TextTemplate.TryParse(text) is not { } template)
        {
            refuse(path, "has a brace that does not belong to a name such as {nama}.");
        }
        else if (template.Names.Except(names).ToList() is { Count: > 0 } unknown)
        {
            refuse(path, $"names {Braced(unknown)}. There is only: {Braced(names)}.");
        }
    }

    public static void Require(string path, string? value, string what, Action<string, string> refuse)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            refuse(path, $"is required: {what}");
        }
    }

    public static void CheckList(string path, List<string?>? words, Action<string, string> refuse)
    {
        if (words?.Any(string.IsNullOrWhiteSpace) == true)
        {
            refuse(path, "must not hold an empty text.");
        }
    }

    public static IReadOnlyList<string> Trimmed(List<string?>? words) => [.. (words ?? []).OfType<string>().Select(word => word.Trim())];

    public static TextTemplate Template(string? text) => TextTemplate.TryParse(text!.Trim())!;

    private static string Braced(IEnumerable<string> names) => string.Join(", ", names.Select(name => $"{{{name}}}"));
}
