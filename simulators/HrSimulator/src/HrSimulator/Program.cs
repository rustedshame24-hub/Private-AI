using HrSimulator;

// Dummy HR system: GET /api/employees, GET /api/attendance and GET /api/attendance/summary with fictional data in memory.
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

// Filtered like /api/attendance; nik links an employee to their attendance.
app.MapGet("/api/employees", (string? nik, string? nama, string? dept, string? kota, string? pendidikan) =>
    TypedResults.Ok(new EmployeeQuery(nik, nama, dept, kota, pendidikan).Apply(DummyHrData.Employees).ToList()));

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

// Days per month, department and status, for questions over long periods.
app.MapGet("/api/attendance/summary", (string? from, string? to) =>
    AttendanceSummary.TryParse(from, to, out var errors) is { } period
        ? Results.Ok(AttendanceSummary.Count(DummyHrData.Attendance, period.From, period.To))
        : Results.ValidationProblem(errors));

await app.RunAsync();
