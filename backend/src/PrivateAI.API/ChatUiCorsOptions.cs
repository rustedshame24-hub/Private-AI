using System.ComponentModel.DataAnnotations;

namespace PrivateAI.API;

/// <summary>
/// Settings from the "Cors" section: which browser pages (origins) may call this API.
/// The chat UI runs on another port, so without this the browser blocks every call.
/// </summary>
internal sealed class ChatUiCorsOptions : IValidatableObject
{
    public const string SectionName = "Cors";

    /// <summary>Exact origins, e.g. http://localhost:3000. Wildcards are refused: any website could then read your chats.</summary>
    public IList<string> AllowedOrigins { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var origin in AllowedOrigins.Where(origin => !IsOrigin(origin)))
        {
            yield return new ValidationResult(
                $"'{origin}' is not an origin. Use scheme, host and port only, e.g. http://localhost:3000.",
                [nameof(AllowedOrigins)]);
        }
    }

    // An origin is exactly what browsers send in the Origin header: no path, no trailing slash, no wildcard.
    private static bool IsOrigin(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && string.Equals(uri.GetLeftPart(UriPartial.Authority), value, StringComparison.OrdinalIgnoreCase);
}
