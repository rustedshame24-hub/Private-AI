using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Learning.Application.CreateTestQuestion;
using PrivateAI.Learning.Application.DeleteTestQuestion;
using PrivateAI.Learning.Application.ListTestQuestions;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Learning;

/// <summary>/api/test-questions: the questions that are asked again after a change, made of answers that went wrong.</summary>
internal static class TestQuestionEndpoints
{
    public static IEndpointRouteBuilder MapTestQuestionEndpoints(this IEndpointRouteBuilder app)
    {
        var questions = app.MapGroup("/api/test-questions").WithTags("Test questions");

        questions.MapGet("/", ListAsync)
            .WithName("ListTestQuestions")
            .WithSummary($"List the test questions, latest first (limit 1-{ListLimit.Max}, default {ListLimit.Default})");

        questions.MapPost("/", CreateAsync)
            .WithName("CreateTestQuestion")
            .WithSummary("Make a test question of a reviewed answer, which takes the answer off the list of reviews")
            .WithDescription("It is a copy: it stays when the conversation it came from is deleted.");

        questions.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteTestQuestion")
            .WithSummary("Delete a test question for good");

        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<TestQuestionResponse>>, ValidationProblem>> ListAsync(
        ISender sender, int? limit, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListTestQuestionsQuery(limit), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return TypedResults.Ok<IReadOnlyList<TestQuestionResponse>>([.. result.Value.Select(TestQuestionResponse.From)]);
    }

    private static async Task<Results<Created<TestQuestionCreatedResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateTestQuestionRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var command = new CreateTestQuestionCommand(
            request.QuestionId, request.Question, request.Before, request.Source, request.MustBeNotFound, request.MustSay, request.MustNotSay);
        var result = await sender.Send(command, cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return result.Value is { } id
            ? TypedResults.Created((string?)null, new TestQuestionCreatedResponse(id))
            : ReviewEndpoints.NotFound(request.QuestionId);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(Guid id, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new DeleteTestQuestionCommand(id), cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Test question not found",
                detail: $"Test question {id} does not exist (anymore).",
                extensions: new Dictionary<string, object?> { ["code"] = "TestQuestionNotFound" });
}
