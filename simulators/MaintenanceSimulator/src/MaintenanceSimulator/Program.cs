// Stand-in for a vendor's maintenance system: an MCP server at /mcp (token required) and read-only REST endpoints
// under /api for looking at the same fictional data by hand.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "HH:mm:ss ";
});

var app = builder.Build();

await app.RunAsync();
