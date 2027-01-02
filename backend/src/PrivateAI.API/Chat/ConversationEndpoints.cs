using System.Diagnostics;
using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.DeleteConversation;
using PrivateAI.Chat.Application.GetConversation;
using PrivateAI.Chat.Application.GetLatestTables;
using PrivateAI.Chat.Application.ListConversations;
using PrivateAI.Chat.Application.RateReply;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Chat;

/// <summary>/api/conversations: list, open and delete conversations, and rate the replies in them.</summary>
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

        conversations.MapGet("/{id:guid}/messages/{messageId:guid}/tables", GetLatestTablesAsync)
            .WithName("GetLatestTables")
            .WithSummary("Look up again what a reply was answered from, for its rows as they are now; nothing of it is saved");

        const string Rating = "/{id:guid}/messages/{messageId:guid}/rating";
        conversations.MapPut(Rating, RateAsync)
            .WithName("RateReply")
            .WithSummary("Say whether a reply is right, or change what was said; 409 for a message that is no answer");

        conversations.MapDelete(Rating, TakeBackRatingAsync)
            .WithName("TakeBackRating")
            .WithSummary("Take the rating of a reply back");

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

    private static async Task<Results<Ok<LatestTablesResponse>, ProblemHttpResult>> GetLatestTablesAsync(
        Guid id, Guid messageId, ISender sender, HttpResponse response, CancellationToken cancellationToken)
    {
        // Rows of a system may be about people: not to be kept by a browser or a proxy either.
        response.Headers.CacheControl = "no-store";
        return await sender.Send(new GetLatestTablesQuery(id, messageId), cancellationToken) is { } latest
            ? TypedResults.Ok(LatestTablesResponse.From(latest))
            : MessageNotFound(messageId);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new DeleteConversationCommand(id), cancellationToken)
            ? TypedResults.NoContent()
            : NotFound(id);

    private static async Task<Results<Ok<MessageRatingResponse>, ValidationProblem, ProblemHttpResult>> RateAsync(
        Guid id, Guid messageId, RateReplyRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RateReplyCommand(id, messageId, request.Verdict, request.Reason, request.Correction), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return result.Value switch
        {
            ReplyRated rated => TypedResults.Ok(MessageRatingResponse.From(rated.Rating)),
            ReplyNotFound => MessageNotFound(messageId),
            NotAnAnswer => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "This message is no answer",
                detail: "Only an answer can be right or wrong, not a question.",
                extensions: new Dictionary<string, object?> { ["code"] = "NotAnAnswer" }),
            var outcome => throw new UnreachableException($"Unhandled outcome {outcome.GetType().Name}."),
        };
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> TakeBackRatingAsync(
        Guid id, Guid messageId, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new TakeBackRatingCommand(id, messageId), cancellationToken)
            ? TypedResults.NoContent()
            : MessageNotFound(messageId);

    private static ProblemHttpResult MessageNotFound(Guid messageId) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Message not found",
            detail: $"Message {messageId} does not exist in this conversation.");

    private static ProblemHttpResult NotFound(Guid id) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Conversation not found",
            detail: $"Conversation {id} does not exist.");
}
