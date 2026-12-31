using System.Reflection;

namespace PrivateAI.SharedKernel.Prompts;

/// <summary>
/// The texts a module tells the model about one subject, from a file in its folder Prompts that is built into the module, so it
/// cannot be missing or changed on a server. What may differ per customer is in the customer's folder instead (ADR-0026).
/// </summary>
/// <remarks>
/// Each text is the part under a heading "## name", sent as it is written there, with the names in braces filled in. What stands
/// above the first heading is for whoever changes the file. Most of these texts were measured: run the quality tests of the
/// subject before and after a change.
/// </remarks>
public sealed class PromptFile
{
    private const string Folder = "Prompts/";
    private const string HeadingStart = "## ";

    private readonly Dictionary<string, TextTemplate> _parts;

    private PromptFile(string name, Dictionary<string, TextTemplate> parts)
    {
        Name = name;
        _parts = parts;
    }

    /// <summary>The file's name, such as "documents.md".</summary>
    public string Name { get; }

    /// <summary>The texts as they are written, by the name of their part.</summary>
    internal IEnumerable<KeyValuePair<string, string>> Texts => _parts.Select(part => KeyValuePair.Create(part.Key, part.Value.Text));

    /// <summary>The text of a part without names in it.</summary>
    /// <exception cref="ArgumentException">There is no such part, or it has names to fill in.</exception>
    public string this[string part] => Write(part);

    /// <summary>Every prompt file of a module.</summary>
    /// <exception cref="FormatException">A file cannot be right.</exception>
    public static IReadOnlyList<PromptFile> BuiltInto(Assembly module)
    {
        ArgumentNullException.ThrowIfNull(module);

        return
        [
            .. module.GetManifestResourceNames()
                .Where(resource => resource.StartsWith(Folder, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .Select(resource => Parse(resource[Folder.Length..], Read(module, resource))),
        ];
    }

    /// <exception cref="FormatException">There is no part, a part is empty or there twice, or it has a brace that belongs to no name.</exception>
    public static PromptFile Parse(string name, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(text);

        var parts = new Dictionary<string, TextTemplate>(StringComparer.Ordinal);
        // The same text for the model whatever line endings Git or an editor wrote.
        foreach (var part in $"\n{text.ReplaceLineEndings("\n")}".Split($"\n{HeadingStart}").Skip(1))
        {
            var (heading, body) = part.IndexOf('\n') is var end and >= 0 ? (part[..end].Trim(), part[end..].Trim()) : (part.Trim(), string.Empty);
            if (body.Length == 0)
            {
                throw new FormatException($"{name}: the part '{heading}' is empty.");
            }

            var template = TextTemplate.TryParse(body)
                ?? throw new FormatException($"{name}: the part '{heading}' has a brace that belongs to no name.");
            if (!parts.TryAdd(heading, template))
            {
                throw new FormatException($"{name}: the part '{heading}' is there twice.");
            }
        }

        return parts.Count > 0 ? new PromptFile(name, parts) : throw new FormatException($"{name}: there is no part, which starts with '{HeadingStart}name'.");
    }

    /// <summary>The text of a part with its names filled in. A value may have braces of its own: they stay as they are.</summary>
    /// <exception cref="ArgumentException">There is no such part, or the values are not exactly the names it has.</exception>
    public string Write(string part, params IReadOnlyList<(string Name, string Value)> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (!_parts.TryGetValue(part, out var template))
        {
            throw new ArgumentException($"{Name} has no part '{part}'.", nameof(part));
        }

        var given = values.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal);
        if (!given.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(template.Names))
        {
            throw new ArgumentException(
                $"The part '{part}' of {Name} has the names [{string.Join(", ", template.Names.Distinct())}], and was given [{string.Join(", ", given.Keys)}].",
                nameof(values));
        }

        return template.Write(name => given[name]);
    }

    private static string Read(Assembly module, string resource)
    {
        using var reader = new StreamReader(module.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }
}
