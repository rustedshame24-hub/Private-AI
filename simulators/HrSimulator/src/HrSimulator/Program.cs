using HrSimulator;

// Dummy HR system: GET /api/employees, GET /api/attendance and GET /api/attendance/summary with fictional data in memory.
// Every request needs the API key, and is logged to the console, so you can watch Private AI call it during a chat.
var builder = WebApplication.CreateBuilder(args);

var apiKey = ApiKey.Read(builder.Configuration);

builder.Services.AddProblemDetails();
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "HH:mm:ss ";
});

var app = builder.Build();

app.UseCallLog(); // first, so that a refused call shows up too
app.UseApiKey(apiKey);

// Filtered like /api/attendance; nik links an employee to their attendance.
app.MapGet("/api/employees", (string? nik, string? nama, string? dept, string? kota, string? pendidikan, string? page, string? pageSize) =>
{
    var errors = new Dictionary<string, string[]>();
    var asked = Page.Parse(page, pageSize, errors);
    return errors.Count > 0
        ? Results.ValidationProblem(errors)
        : Results.Ok(asked.Of(new EmployeeQuery(nik, nama, dept, kota, pendidikan).Apply(DummyHrData.Employees)));
});

app.MapGet("/api/attendance", (
    string? nik, string? nama, string? dept, string? from, string? to, string? status, string? page, string? pageSize) =>
{
    var query = AttendanceQuery.TryParse(nik, nama, dept, from, to, status, out var errors);
    var asked = Page.Parse(page, pageSize, errors);
    if (query is null || errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var records = query.Apply(DummyHrData.Attendance).Select(record => record.ToJson()).ToList();
    return Results.Ok(new AttendanceListJson(records.Count, asked.Of(records)));
});

// Days per month, department and status, for questions over long periods.
app.MapGet("/api/attendance/summary", (string? from, string? to) =>
    AttendanceSummary.TryParse(from, to, out var errors) is { } period
        ? Results.Ok(AttendanceSummary.Count(DummyHrData.Attendance, period.From, period.To))
        : Results.ValidationProblem(errors));

await app.RunAsync();
