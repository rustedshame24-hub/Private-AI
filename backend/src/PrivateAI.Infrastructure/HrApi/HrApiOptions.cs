using System.ComponentModel.DataAnnotations;

namespace PrivateAI.Infrastructure.HrApi;

/// <summary>Settings from the "HrApi" section of appsettings.json; validated when the API starts.</summary>
public sealed class HrApiOptions
{
    public const string SectionName = "HrApi";

    /// <summary>
    /// Address of the HR system's API. The default is the dummy in simulators/HrSimulator/src/HrSimulator; the real address goes in
    /// appsettings.Production.json or the environment variable HrApi__BaseUrl.
    /// </summary>
    [Required]
    public Uri BaseUrl { get; set; } = new("http://localhost:5090/");

    /// <summary>
    /// The key the HR system asks for, sent as X-Api-Key; nothing is sent without one. A secret: it goes in user-secrets
    /// (scripts/set-connector-secrets.ps1) or the environment variable HrApi__ApiKey, never in appsettings.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Longest wait for the HR system. Short, because the user is waiting for a chat reply and the model is
    /// told the data is unavailable rather than left hanging.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:02:00")]
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(10);
}
