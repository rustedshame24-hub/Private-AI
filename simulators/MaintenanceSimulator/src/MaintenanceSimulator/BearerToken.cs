using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Primitives;

namespace MaintenanceSimulator;

internal static class BearerToken
{
    private const string Scheme = "Bearer ";

    /// <summary>Whether the Authorization header carries the expected token; compared in constant time.</summary>
    public static bool Matches(StringValues header, string expected)
    {
        var value = header.ToString();
        return value.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)
            && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(value[Scheme.Length..].Trim()), Encoding.UTF8.GetBytes(expected));
    }
}
