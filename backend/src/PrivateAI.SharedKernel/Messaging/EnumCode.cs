using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace PrivateAI.SharedKernel.Messaging;

/// <summary>The words the API uses for the values of an enum: their names in camelCase, such as "wrongSource".</summary>
public static class EnumCode
{
    public static string Of<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    /// <summary>Every word there is, in the order of the enum.</summary>
    public static IReadOnlyList<string> All<T>()
        where T : struct, Enum => [.. Enum.GetValues<T>().Select(Of)];

    /// <summary>Reads exactly such a word. A number or another letter case is not one, unlike with <see cref="Enum.TryParse{T}(string, out T)"/>.</summary>
    public static bool TryRead<T>([NotNullWhen(true)] string? code, out T value)
        where T : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<T>())
        {
            if (string.Equals(Of(candidate), code, StringComparison.Ordinal))
            {
                value = candidate;
                return true;
            }
        }

        value = default;
        return false;
    }
}
