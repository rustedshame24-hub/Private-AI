using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.API.Contracts;
using PrivateAI.Application.Connectors;
using PrivateAI.Application.Conversations;

namespace PrivateAI.API.Endpoints;

/// <summary>GET/DELETE /api/conversations: simple reads and deletes go straight to the repository.</summary>
internal static class ConversationEndpoints
{
    private const int DefaultListLimit = 50;
    private const int MaxListLimit = 200;

    public static IEndpointRouteBuilder MapConversationEndpoints(this IEndpointRouteBuilder app)
    {
        var conversations = app.MapGroup("/api/conversations").WithTags("Conversations");

        conversations.MapGet("/", ListAsync)
            .WithName("ListConversations")
            .WithSummary($"List conversations, most recently updated first (limit 1-{MaxListLimit}, default {DefaultListLimit})");

        conversations.MapGet("/{id:guid}", GetAsync)
            .WithName("GetConversation")
            .WithSummary("Get one conversation with all its messages");

        conversations.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteConversation")
            .WithSummary("Delete a conversation and all its messages");

        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<ConversationSummary>>, ValidationProblem>> ListAsync(
        IConversationRepository repository, int? limit, CancellationToken cancellationToken)
    {
        var take = limit ?? DefaultListLimit;
        if (take is < 1 or > MaxListLimit)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["limit"] = [$"limit must be between 1 and {MaxListLimit}."],
            });
        }

        return TypedResults.Ok(await repository.ListAsync(take, cancellationToken));
    }

    private static async Task<Results<Ok<ConversationResponse>, ProblemHttpResult>> GetAsync(
        Guid id, IConversationRepository repository, IConnectorRegistry connectors, CancellationToken cancellationToken)
    {
        var conversation = await repository.GetAsync(id, cancellationToken);
        return conversation is null
            ? NotFound(id)
            : TypedResults.Ok(ConversationResponse.From(conversation, connectors.Sources));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, IConversationRepository repository, CancellationToken cancellationToken) =>
        await repository.DeleteAsync(id, cancellationToken)
            ? TypedResults.NoContent()
            : NotFound(id);

    private static ProblemHttpResult NotFound(Guid id) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Conversation not found",
            detail: $"Conversation {id} does not exist.");
}
