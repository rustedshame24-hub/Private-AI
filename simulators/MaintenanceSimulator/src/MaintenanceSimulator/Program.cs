using MaintenanceSimulator;
using Microsoft.AspNetCore.Mvc;

// Stand-in for a vendor's maintenance system: an MCP server at /mcp (token required) and read-only REST endpoints
// under /api for looking at the same fictional data by hand.
const int MinimumTokenLength = 32;

var builder = WebApplication.CreateBuilder(args);

var token = builder.Configuration["Maintenance:ApiToken"];
if (string.IsNullOrWhiteSpace(token) || token.Length < MinimumTokenLength)
{
    throw new InvalidOperationException(
        $"Maintenance:ApiToken is missing or shorter than {MinimumTokenLength} characters. Run scripts/set-connector-secrets.ps1.");
}

builder.Services.AddProblemDetails();
builder.Services.AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true) // every call stands alone: no session to keep
    .WithTools<MaintenanceTools>()
    .WithRequestFilters(filters => filters.AddCallToolFilter(ToolCallLog.Filter));
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "HH:mm:ss ";
});

var app = builder.Build();

app.UseCallLog();

// The MCP door needs the token; the REST endpoints do not (they show fictional data on localhost).
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase),
    mcp => mcp.Use(async (context, next) =>
    {
        if (!BearerToken.Matches(context.Request.Headers.Authorization, token))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = "Bearer";
            return;
        }

        await next(context);
    }));

app.MapMcp("/mcp");

// Read-only REST endpoints over the same data as the MCP tools, without a token, so the data can be looked at in a
// browser. Private AI does not call these.
var api = app.MapGroup("/api");
api.MapGet("/assets", (string? line, string? status) =>
    Answer(() => new Rows<Asset>(MaintenanceQueries.ListAssets(line, status))));
api.MapGet("/work-orders", (string? asset, string? type, string? status, string? priority, string? from, string? to) =>
    Answer(() => new Rows<WorkOrderRow>(MaintenanceQueries.ListWorkOrders(asset, type, status, priority, from, to))));
api.MapGet("/work-orders/summary", ([FromQuery(Name = "group_by")] string? groupBy, string? from, string? to, string? type, string? status) =>
    Answer(() => new Rows<CountRow>(MaintenanceQueries.WorkOrderSummary(groupBy, from, to, type, status))));
api.MapGet("/work-orders/{number}", (string number) => Answer(() => MaintenanceQueries.GetWorkOrder(number)));
api.MapGet("/downtime/summary", ([FromQuery(Name = "group_by")] string? groupBy, string? from, string? to) =>
    Answer(() => new Rows<DowntimeRow>(MaintenanceQueries.DowntimeSummary(groupBy, from, to))));
api.MapGet("/maintenance-schedule", (string? asset, string? from, string? to, bool? overdue) =>
    Answer(() => new Rows<ScheduledTask>(MaintenanceQueries.ListSchedule(asset, from, to, overdue))));
api.MapGet("/spare-parts", (string? asset, [FromQuery(Name = "below_minimum")] bool? belowMinimum) =>
    Answer(() => new Rows<SparePart>(MaintenanceQueries.ListSpareParts(asset, belowMinimum))));

await app.RunAsync();

// A refused request is the caller's to fix: a 400 that says why.
static IResult Answer<T>(Func<T> query)
{
    try
    {
        return Results.Ok(query());
    }
    catch (MaintenanceQueryException refused)
    {
        return Results.Problem(refused.Message, statusCode: StatusCodes.Status400BadRequest);
    }
}
