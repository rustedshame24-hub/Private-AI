using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Learning.Application.DecideReview;
using PrivateAI.Learning.Application.GetAnswerToReview;
using PrivateAI.Learning.Application.ListAnswersToReview;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Learning;

/// <summary>/api/reviews: the answers that went wrong, how they were made, and what was decided about them.</summary>
internal static class ReviewEndpoints
{
    public static IEndpointRouteBuilder MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        var reviews = app.MapGroup("/api/reviews").WithTags("Reviews");

        reviews.MapGet("/", ListAsync)
            .WithName("ListReviews")
            .WithSummary($"List the answers still to be looked at, latest question first (limit 1-{ListLimit.Max}, default {ListLimit.Default})")
            .WithDescription(
                "Answers the user rated wrong, and those with a problem code recognised (reason: ratedWrong, notFound, toolFailed, " +
                "needsCheck or noAnswer), unless the user rated them right. One that was decided about is left out, until it is " +
                "rated wrong after that.");

        reviews.MapGet("/{questionId:guid}", GetAsync)
            .WithName("GetReview")
            .WithSummary("How the question of one of these answers was answered");

        reviews.MapPut("/{questionId:guid}/decision", DecideAsync)
            .WithName("DecideReview")
            .WithSummary("Decide about an answer, which takes it off the list: done or ignored");

        return app;
    }

    private static async Task<Results<Ok<ReviewListResponse>, ValidationProblem>> ListAsync(
        ISender sender, string? reason, int? limit, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListAnswersToReviewQuery(reason, limit), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return TypedResults.Ok(ReviewListResponse.From(result.Value));
    }

    private static async Task<Results<Ok<ReviewResponse>, ProblemHttpResult>> GetAsync(
        Guid questionId, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new GetAnswerToReviewQuery(questionId), cancellationToken) is { } answer
            ? TypedResults.Ok(ReviewResponse.From(answer))
            : NotFound(questionId);

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> DecideAsync(
        Guid questionId, DecideReviewRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new DecideReviewCommand(questionId, request.Decision), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return result.Value ? TypedResults.NoContent() : NotFound(questionId);
    }

    internal static ProblemHttpResult NotFound(Guid questionId) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Nothing to review",
            detail: $"Question {questionId} does not exist, or there is no reason to look at its answer.",
            extensions: new Dictionary<string, object?> { ["code"] = "NothingToReview" });
}
