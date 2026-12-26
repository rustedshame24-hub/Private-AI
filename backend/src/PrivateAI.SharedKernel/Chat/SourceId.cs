using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// Which answer source: a built-in one such as "attendance", or the id a connector file gives its system, such as
/// "gudang". The same text is used in the API, in the database and in the configuration.
/// </summary>
public sealed partial record SourceId
{
    public const int MaxLength = 32;

    /// <summary>What a request says instead of an id to let the model choose the source; never an id itself.</summary>
    public const string Auto = "auto";

    /// <exception cref="ArgumentException">The text is not an id (<see cref="IsValid"/>).</exception>
    public SourceId(string value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentException(
                "An answer source id is 2 to 32 characters: lowercase letters, digits and '-', starting with a letter, and not 'auto'.", nameof(value));
        }

        Value = value;
    }

    public string Value { get; }

    public static bool IsValid([NotNullWhen(true)] string? value) => value is not null and not Auto && Pattern().IsMatch(value);

    public override string ToString() => Value;

    // \z and not $, which would accept a line break at the end.
    [GeneratedRegex(@"\A[a-z][a-z0-9-]{1,31}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
