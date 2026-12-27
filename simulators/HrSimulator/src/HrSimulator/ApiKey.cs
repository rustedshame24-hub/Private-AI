using System.Security.Cryptography;
using System.Text;

namespace HrSimulator;

/// <summary>Every /api endpoint needs the caller's key in the X-Api-Key header; without the right one the answer is a 401.</summary>
internal static class ApiKey
{
    public const string Setting = "Hr:ApiKey";

    private const string Header = "X-Api-Key";
    private const int MinimumLength = 32;

    /// <summary>The key callers must send.</summary>
    /// <exception cref="InvalidOperationException">There is none, or it is short enough to guess.</exception>
    public static string Read(IConfiguration configuration) =>
        configuration[Setting]?.Trim() is { Length: >= MinimumLength } key
            ? key
            : throw new InvalidOperationException(
                $"{Setting} is missing or shorter than {MinimumLength} characters. Run scripts/set-connector-secrets.ps1.");

    public static IApplicationBuilder UseApiKey(this IApplicationBuilder app, string key)
    {
        var expected = Encoding.UTF8.GetBytes(key);
        return app.UseWhen(
            context => context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase),
            api => api.Use(async (context, next) =>
            {
                // Compared in constant time, so the time an answer takes says nothing about the key.
                if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(context.Request.Headers[Header].ToString()), expected))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }

                await next(context);
            }));
    }
}
