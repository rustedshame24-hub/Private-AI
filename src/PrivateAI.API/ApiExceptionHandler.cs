using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Conversations;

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
