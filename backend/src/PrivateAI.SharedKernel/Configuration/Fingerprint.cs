using System.Security.Cryptography;
using System.Text;

namespace PrivateAI.SharedKernel.Configuration;

/// <summary>
/// Tells one set of texts from another by what is in them. A number that is raised by hand would be forgotten once, and two
/// different sets would then look the same.
/// </summary>
public static class Fingerprint
{
    /// <summary>Enough to never see two sets with the same one, and short enough to read out loud.</summary>
    private const int Length = 12;

    /// <param name="texts">Each with a name of its own. Their order does not count, and neither do line endings.</param>
    public static string Of(IEnumerable<(string Name, string Text)> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);

        var joined = string.Concat(texts
            .OrderBy(text => text.Name, StringComparer.Ordinal)
            .Select(text => $"{text.Name}\0{text.Text.ReplaceLineEndings("\n")}\0"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(joined)))[..Length];
    }
}
