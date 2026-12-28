using PrivateAI.SharedKernel.Diagnostics;

namespace PrivateAI.API;

/// <summary>Gives every response the id its work was logged with, so a user can report it and an operator can search for it.</summary>
internal static class TraceIdHeader
{
    public const string Name = "X-Trace-Id";

    /// <summary>Call before the exception handler, so that an error has the header too.</summary>
    public static IApplicationBuilder UseTraceIdHeader(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (CurrentTrace.Id is { } traceId)
            {
                // Only as the response starts: the exception handler clears the headers set before.
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers[Name] = traceId;
                    return Task.CompletedTask;
                });
            }

            return next(context);
        });
}
