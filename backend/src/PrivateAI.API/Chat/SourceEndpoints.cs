using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Chat.Application.ListSources;

namespace PrivateAI.API.Chat;

/// <summary>GET /api/sources: where answers can come from, so the UI does not have to know them.</summary>
internal static class SourceEndpoints
{
    public static IEndpointRouteBuilder MapSourceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/sources", ListAsync)
            .WithTags("Chat")
            .WithName("ListSources")
            .WithSummary("List the answer sources that can be asked, in the order to show them");

        return app;
    }

    private static async Task<Ok<IReadOnlyList<SourceResponse>>> ListAsync(ISender sender, CancellationToken cancellationToken)
    {
        var sources = await sender.Send(new ListSourcesQuery(), cancellationToken);
        return TypedResults.Ok<IReadOnlyList<SourceResponse>>([.. sources.Select(SourceResponse.From)]);
    }
}

/// <param name="Id">Names the source in POST /api/chat and in a reply's answerSource.</param>
/// <param name="Label">The name to show.</param>
/// <param name="About">What can be asked, to show on the start page; null for a source that should not be listed there.</param>
/// <param name="System">The system its data comes from; null when it looks nothing up in one.</param>
internal sealed record SourceResponse(string Id, string Label, string? About, string? System)
{
    public static SourceResponse From(SourceDetails source) => new(source.Id.Value, source.Label, source.About, source.System);
}
