using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.API.Contracts;
using PrivateAI.Application.Connectors;

namespace PrivateAI.API.Endpoints;

/// <summary>GET /api/connectors: the systems registered by connector files, for the administrator who pins their tools.</summary>
internal static class ConnectorEndpoints
{
    public static IEndpointRouteBuilder MapConnectorEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/connectors", ListAsync)
            .WithTags("Connectors")
            .WithName("ListConnectors")
            .WithSummary("List the connectors with their tools: which are offered, why the others are not, and each tool's sha256 to pin");

        return app;
    }

    // A system not connected yet is tried first (at most once per ConnectorRegistry.RetryAfter), so the list shows the
    // state now, also right after the start, when the administrator reads it to pin the tools.
    private static async Task<Ok<IReadOnlyList<ConnectorResponse>>> ListAsync(ConnectorRegistry registry, CancellationToken cancellationToken)
    {
        await registry.ConnectAllAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<ConnectorResponse>>([.. registry.Statuses.Select(ConnectorResponse.From)]);
    }
}
