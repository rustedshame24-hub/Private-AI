using System.Diagnostics;

namespace MaintenanceSimulator;

/// <summary>
/// Writes one console line per HTTP request, so you can watch the system being called:
/// <c>17:40:01 info: MaintenanceSimulator.CallLog[1] GET /api/work-orders?status=open -> 200 in 3 ms</c>.
/// Every MCP call is a <c>POST /mcp</c>; <see cref="ToolCallLog"/> says which tool it was.
/// </summary>
/// <remarks>Logging the query string is fine for fictional data; a real system must not log personal data like this.</remarks>
internal static partial class CallLog
{
    public static IApplicationBuilder UseCallLog(this IApplicationBuilder app)
    {
        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(CallLog));
        return app.Use(async (context, next) =>
        {
            var started = Stopwatch.GetTimestamp();
            await next(context);
            LogCall(
                logger,
                context.Request.Method,
                $"{context.Request.Path}{context.Request.QueryString}",
                context.Response.StatusCode,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        });
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "{Method} {PathAndQuery} -> {StatusCode} in {ElapsedMs:F0} ms")]
    private static partial void LogCall(ILogger logger, string method, string pathAndQuery, int statusCode, double elapsedMs);
}
