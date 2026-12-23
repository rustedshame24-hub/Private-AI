using System.Diagnostics;

namespace HrSimulator;

/// <summary>
/// Writes one console line per request, so you can watch Private AI call the HR system during a chat:
/// <c>17:40:01 info: HrSimulator.CallLog[1] GET /api/attendance?nik=K-001 -> 200 in 3 ms</c>.
/// </summary>
/// <remarks>
/// Logging the query string is fine for fictional data. A real HR system must not write employee numbers
/// or names into its logs like this.
/// </remarks>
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
