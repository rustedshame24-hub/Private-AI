using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Sources.Connectors.ListConnectors;

namespace PrivateAI.API.Sources;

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

    private static async Task<Ok<IReadOnlyList<ConnectorResponse>>> ListAsync(ISender sender, CancellationToken cancellationToken)
    {
        var connectors = await sender.Send(new ListConnectorsQuery(), cancellationToken);
        return TypedResults.Ok<IReadOnlyList<ConnectorResponse>>([.. connectors.Select(ConnectorResponse.From)]);
    }
}
