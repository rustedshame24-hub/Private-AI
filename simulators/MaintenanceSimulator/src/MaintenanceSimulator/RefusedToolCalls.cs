using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace MaintenanceSimulator;

/// <summary>
/// A refused request is the caller's to fix, not a fault of the system: it goes back as a tool error whose text says
/// why (so a model can correct itself), and the console shows one warning line instead of a stack trace.
/// </summary>
internal static partial class RefusedToolCalls
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            try
            {
                return await next(context, cancellationToken);
            }
            catch (MaintenanceQueryException refused)
            {
                var logger = context.Services!.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RefusedToolCalls));
                LogRefused(logger, context.Params?.Name ?? "?", refused.Message);
                return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = refused.Message }] };
            }
        };

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Tool {Tool} refused: {Reason}")]
    private static partial void LogRefused(ILogger logger, string tool, string reason);
}
