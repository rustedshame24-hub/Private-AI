using MockHrApi;

// Dummy HR system: GET /api/employees and GET /api/attendance with fictional data in memory.
// Every request is logged to the console, so you can watch Private AI call it during a chat.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "HH:mm:ss ";
});

var app = builder.Build();

app.UseCallLog();

app.MapGet("/api/employees", () => TypedResults.Ok(DummyHrData.Employees));

app.MapGet("/api/attendance", (string? nik, string? nama, string? dept, string? from, string? to, string? status) =>
{
    var query = AttendanceQuery.TryParse(nik, nama, dept, from, to, status, out var errors);
    if (query is null)
    {
        return Results.ValidationProblem(errors);
    }

    var records = query.Apply(DummyHrData.Attendance).Select(record => record.ToJson()).ToList();
    return Results.Ok(new AttendanceListJson(records.Count, records));
});

await app.RunAsync();
