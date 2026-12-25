using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.DeleteConversation;
using PrivateAI.Chat.Application.GetConversation;
using PrivateAI.Chat.Application.ListConversations;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Chat;

/// <summary>GET/DELETE /api/conversations: list, open and delete conversations.</summary>
internal static class ConversationEndpoints
{
    public static IEndpointRouteBuilder MapConversationEndpoints(this IEndpointRouteBuilder app)
    {
        var conversations = app.MapGroup("/api/conversations").WithTags("Conversations");

        conversations.MapGet("/", ListAsync)
            .WithName("ListConversations")
            .WithSummary($"List conversations, most recently updated first (limit 1-{ListLimit.Max}, default {ListLimit.Default})");

        conversations.MapGet("/{id:guid}", GetAsync)
            .WithName("GetConversation")
            .WithSummary("Get one conversation with all its messages");

        conversations.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteConversation")
            .WithSummary("Delete a conversation and all its messages");

        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<ConversationSummary>>, ValidationProblem>> ListAsync(
        ISender sender, int? limit, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListConversationsQuery(limit), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return TypedResults.Ok(result.Value);
    }

    private static async Task<Results<Ok<ConversationResponse>, ProblemHttpResult>> GetAsync(
        Guid id, ISender sender, CancellationToken cancellationToken)
    {
        var conversation = await sender.Send(new GetConversationQuery(id), cancellationToken);
        return conversation is null
            ? NotFound(id)
            : TypedResults.Ok(ConversationResponse.From(conversation));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new DeleteConversationCommand(id), cancellationToken)
            ? TypedResults.NoContent()
            : NotFound(id);

    private static ProblemHttpResult NotFound(Guid id) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Conversation not found",
            detail: $"Conversation {id} does not exist.");
}
