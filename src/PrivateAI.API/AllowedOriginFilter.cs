using Microsoft.Extensions.Options;

namespace PrivateAI.API;

/// <summary>
/// Cross-site request protection for endpoints a plain HTML form can reach. CORS does not stop those: a page
/// on any website may POST a multipart form here without asking, and only reading the answer is blocked.
/// Browsers always send Origin with such a request, so it must be the chat UI or this API itself.
/// </summary>
/// <remarks>
/// Requests without Origin come from tools (curl, scripts, tests), not from a browser visiting another site.
/// The check runs before the endpoint reads the body, so a refused upload is never read or stored.
/// </remarks>
internal sealed class AllowedOriginFilter(IOptions<ChatUiCorsOptions> cors) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var request = context.HttpContext.Request;
        var origins = request.Headers.Origin;
        if (origins.Count == 0 || (origins.Count == 1 && IsAllowed(origins.ToString(), request)))
        {
            return await next(context);
        }

        return TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Request from another website refused",
            detail: $"This endpoint only accepts requests from the chat UI or the API itself, not from '{origins}'.",
            extensions: new Dictionary<string, object?> { ["code"] = "OriginNotAllowed" });
    }

    private bool IsAllowed(string origin, HttpRequest request) =>
        cors.Value.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase)
        || string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase);
}
