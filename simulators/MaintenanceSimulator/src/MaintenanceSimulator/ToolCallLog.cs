using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace MaintenanceSimulator;

/// <summary>
/// Every MCP tool call, as one console line with the tool, its arguments and what came back:
/// <c>list_spare_parts(asset=M-07, below_minimum=true) -> 2 rows in 4 ms</c>.
/// A refused request is the caller's to fix, not a fault of the system: it goes back as a tool error whose text says
/// why (so a model can correct itself), and is logged as one warning line instead of a stack trace.
/// </summary>
internal static partial class ToolCallLog
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            var logger = context.Services!.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ToolCallLog));
            var call = Describe(context.Params);
            var started = Stopwatch.GetTimestamp();
            try
            {
                var result = await next(context, cancellationToken);
                LogCall(logger, call, Outcome(result), Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                return result;
            }
            catch (MaintenanceQueryException refused)
            {
                LogRefused(logger, call, refused.Message);
                return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = refused.Message }] };
            }
        };

    private static string Describe(CallToolRequestParams? call)
    {
        var arguments = call?.Arguments?.Select(argument =>
            $"{argument.Key}={(argument.Value.ValueKind == JsonValueKind.String ? argument.Value.GetString() : argument.Value.GetRawText())}");
        return $"{call?.Name ?? "?"}({string.Join(", ", arguments ?? [])})";
    }

    private static string Outcome(CallToolResult result) =>
        result.IsError == true ? "tool error"
        : result.StructuredContent is { ValueKind: JsonValueKind.Object } data
            && data.TryGetProperty("rows", out var rows)
            && rows.ValueKind == JsonValueKind.Array
            ? $"{rows.GetArrayLength()} rows"
            : "ok";

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "{Call} -> {Outcome} in {ElapsedMs:F0} ms")]
    private static partial void LogCall(ILogger logger, string call, string outcome, double elapsedMs);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "{Call} refused: {Reason}")]
    private static partial void LogRefused(ILogger logger, string call, string reason);
}
