using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PrivateAI.Chat.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.API;

/// <summary>
/// Turns expected failures into clear HTTP answers (RFC 7807 problem details) with a "code" the UI
/// can act on. Anything else falls through to the default handler: 500 without internal details.
/// </summary>
internal sealed partial class ApiExceptionHandler(
    IProblemDetailsService problemDetailsService, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = exception switch
        {
            ChatModelException { Error: ChatModelError.Unavailable or ChatModelError.ModelNotFound } model =>
                Problem(StatusCodes.Status503ServiceUnavailable, "The AI model is not available", model.Message, model.Error.ToString()),
            ChatModelException model =>
                Problem(StatusCodes.Status502BadGateway, "The AI model failed", model.Message, model.Error.ToString()),
            ConversationConflictException conflict =>
                Problem(StatusCodes.Status409Conflict, "The conversation was changed by another request", conflict.Message, "Conflict"),
            EmbeddingModelException { Error: EmbeddingModelError.Unavailable or EmbeddingModelError.ModelNotFound } embedding =>
                Problem(StatusCodes.Status503ServiceUnavailable, "The embedding model is not available", embedding.Message, $"Embedding{embedding.Error}"),
            EmbeddingModelException embedding =>
                Problem(StatusCodes.Status502BadGateway, "The embedding model failed", embedding.Message, $"Embedding{embedding.Error}"),
            KnowledgeIndexException { Error: KnowledgeIndexError.Preparing } index =>
                Problem(StatusCodes.Status503ServiceUnavailable, "The knowledge index is being prepared", index.Message, "KnowledgeIndexPreparing"),
            KnowledgeIndexException index =>
                Problem(StatusCodes.Status503ServiceUnavailable, "The knowledge index is not available", index.Message, "KnowledgeIndexUnavailable"),
            AccessDeniedException =>
                Problem(StatusCodes.Status403Forbidden, "Not allowed", "You do not have access to this.", "AccessDenied"),
            // Thrown for unreadable request bodies when RouteHandlerOptions.ThrowOnBadRequest is on (Development)
            // and by Kestrel for bodies over its size limit; it carries the right status (400, 413).
            BadHttpRequestException badRequest =>
                Problem(badRequest.StatusCode, "The request is not valid", badRequest.Message, "BadRequest"),
            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        LogExpectedFailure(logger, problem.Status!.Value, exception.Message);
        httpContext.Response.StatusCode = problem.Status.Value;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static ProblemDetails Problem(int status, string title, string detail, string code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["code"] = code;
        return problem;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request failed with {StatusCode}: {Reason}")]
    private static partial void LogExpectedFailure(ILogger logger, int statusCode, string reason);
}
