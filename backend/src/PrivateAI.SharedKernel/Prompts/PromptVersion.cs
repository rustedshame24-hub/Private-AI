using PrivateAI.SharedKernel.Configuration;

namespace PrivateAI.SharedKernel.Prompts;

/// <summary>Which prompts an answer was written with: the <see cref="Fingerprint"/> of every text in the prompt files.</summary>
public sealed record PromptVersion
{
    private PromptVersion(string value) => Value = value;

    public string Value { get; }

    /// <summary>The version of these files together. Their order, and what the model does not see of them, do not count.</summary>
    public static PromptVersion Of(IEnumerable<PromptFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        return new PromptVersion(Fingerprint.Of(files.SelectMany(file => file.Texts.Select(part => ($"{file.Name}#{part.Key}", part.Value)))));
    }

    public override string ToString() => Value;
}
