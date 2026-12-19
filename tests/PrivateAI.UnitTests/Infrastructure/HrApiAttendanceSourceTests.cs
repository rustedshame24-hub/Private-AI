using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.Application.Attendance;
using PrivateAI.Infrastructure.HrApi;
using PrivateAI.UnitTests.AI;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// The HTTP client for the HR system's attendance API (today the dummy in mocks/MockHrApi). The HR JSON
/// stays inside this adapter: the rest of Private AI only sees <see cref="AttendanceRecord"/>.
/// </summary>
public sealed class HrApiAttendanceSourceTests
{
    private static readonly Uri HrUrl = new("http://localhost:5090/");

    private static readonly DateOnly December2 = new(2026, 12, 2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- The request ---

    [Fact]
    public async Task An_employee_number_is_asked_for_with_the_date_range()
    {
        var handler = Replying(Empty);

        await CreateSource(handler).FindAsync(new AttendanceLookup("0098383", null, null, new(2026, 1, 12), new(2026, 1, 14)), Ct);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(new Uri(HrUrl, "api/attendance?nik=0098383&from=2026-01-12&to=2026-01-14"), request.Uri);
    }

    [Fact]
    public async Task A_name_and_a_department_are_sent_escaped()
    {
        var handler = Replying(Empty);

        await CreateSource(handler).FindAsync(new AttendanceLookup(null, "Siti & Co", "Quality Control", December2, December2), Ct);

        Assert.Equal(
            "?nama=Siti%20%26%20Co&dept=Quality%20Control&from=2026-12-02&to=2026-12-02",
            Assert.Single(handler.Requests).Uri!.Query);
    }

    // --- The answer ---

    [Fact]
    public async Task Records_are_read_from_the_hr_json()
    {
        var handler = Replying("""
            {"total":3,"records":[
              {"nik":"K-001","nama":"Budi Santoso","dept":"Produksi","tgl":"2026-12-02","in":"08:25","out":"17:20","status":"Hadir"},
              {"nik":"K-002","nama":"Siti Aminah","dept":"Produksi","tgl":"2026-12-03","in":null,"out":null,"status":"Sakit"},
              {"nik":"K-005","nama":"Agus Setiawan","dept":"Gudang","tgl":"2026-12-07","in":"07:55","out":null,"status":"Hadir"}
            ]}
            """);

        var records = await CreateSource(handler).FindAsync(AnyLookup, Ct);

        Assert.Equal(
            [
                new AttendanceRecord("K-001", "Budi Santoso", "Produksi", December2, new(8, 25), new(17, 20), AttendanceStatus.Present),
                new AttendanceRecord("K-002", "Siti Aminah", "Produksi", new(2026, 12, 3), null, null, AttendanceStatus.Sick),
                new AttendanceRecord("K-005", "Agus Setiawan", "Gudang", new(2026, 12, 7), new(7, 55), null, AttendanceStatus.Present),
            ],
            records);
    }

    [Fact]
    public async Task Leave_is_read_as_leave()
    {
        var handler = Replying(Body(Record(status: "Cuti", clockIn: null, clockOut: null)));

        var record = Assert.Single(await CreateSource(handler).FindAsync(AnyLookup, Ct));

        Assert.Equal(AttendanceStatus.Leave, record.Status);
    }

    [Fact]
    public async Task Records_come_back_by_date_then_employee_number_whatever_order_the_hr_system_uses()
    {
        var handler = Replying(Body(
            Record(nik: "K-002", date: "2026-12-03"),
            Record(nik: "K-002", date: "2026-12-02"),
            Record(nik: "K-001", date: "2026-12-03")));

        var records = await CreateSource(handler).FindAsync(AnyLookup, Ct);

        Assert.Equal(
            [("2026-12-02", "K-002"), ("2026-12-03", "K-001"), ("2026-12-03", "K-002")],
            records.Select(record => (record.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), record.EmployeeNumber)));
    }

    [Fact]
    public async Task No_records_is_an_empty_list()
    {
        var records = await CreateSource(Replying(Empty)).FindAsync(AnyLookup, Ct);

        Assert.Empty(records);
    }

    // --- Failures ---

    [Fact]
    public async Task An_unreachable_hr_api_is_unavailable_and_the_message_names_the_address_only()
    {
        var handler = FakeHttpMessageHandler.Throwing(new HttpRequestException("Connection refused"));

        var error = await Assert.ThrowsAsync<AttendanceSourceException>(
            () => CreateSource(handler).FindAsync(new AttendanceLookup("0098383", null, null, December2, December2), Ct));

        Assert.Equal(AttendanceSourceError.Unavailable, error.Error);
        Assert.Contains(HrUrl.ToString(), error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("0098383", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_timeout_is_unavailable()
    {
        var handler = FakeHttpMessageHandler.Throwing(new TaskCanceledException("The request timed out."));

        var error = await Assert.ThrowsAsync<AttendanceSourceException>(() => CreateSource(handler).FindAsync(AnyLookup, Ct));

        Assert.Equal(AttendanceSourceError.Unavailable, error.Error);
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_turned_into_an_hr_error()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var handler = new FakeHttpMessageHandler((_, token) => Task.FromCanceled<HttpResponseMessage>(token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateSource(handler).FindAsync(AnyLookup, cancelled.Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task An_error_status_is_failed(HttpStatusCode status)
    {
        var handler = FakeHttpMessageHandler.Returning(status, """{"title":"Something went wrong"}""");

        var error = await Assert.ThrowsAsync<AttendanceSourceException>(() => CreateSource(handler).FindAsync(AnyLookup, Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
        Assert.Contains(((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture), error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"records":null}""")]
    [InlineData("""{"records":[null]}""")]
    [InlineData("""{"records":[{"nama":"Budi","dept":"Produksi","tgl":"2026-12-02","in":"07:50","out":"17:00","status":"Hadir"}]}""")]
    public async Task An_answer_that_is_not_an_attendance_list_is_failed(string body)
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(() => CreateSource(Replying(body)).FindAsync(AnyLookup, Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
    }

    [Theory]
    [InlineData("02-12-2026", "07:50", "Hadir")]
    [InlineData("2026-12-02", "7.50", "Hadir")]
    [InlineData("2026-12-02", "07:50", "Izin")]
    public async Task A_record_with_an_unknown_date_time_or_status_is_failed(string date, string clockIn, string status)
    {
        var handler = Replying(Body(Record(date: date, clockIn: clockIn, status: status)));

        var error = await Assert.ThrowsAsync<AttendanceSourceException>(() => CreateSource(handler).FindAsync(AnyLookup, Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
    }

    // --- Employees (linked to attendance by nik) ---

    [Fact]
    public async Task Employees_are_asked_for_with_their_filters_escaped()
    {
        var handler = Replying("[]");

        await CreateSource(handler).FindEmployeesAsync(new EmployeeLookup("K-002", "Siti & Co", "Quality Control"), Ct);

        Assert.Equal(new Uri(HrUrl, "api/employees?nik=K-002&nama=Siti%20%26%20Co&dept=Quality%20Control"), Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task City_and_education_level_are_sent_as_kota_and_pendidikan()
    {
        var handler = Replying("[]");

        await CreateSource(handler).FindEmployeesAsync(new EmployeeLookup(null, null, null, "Bekasi", "S1"), Ct);

        Assert.Equal(new Uri(HrUrl, "api/employees?kota=Bekasi&pendidikan=S1"), Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task Without_filters_every_employee_is_asked_for()
    {
        var handler = Replying("[]");

        await CreateSource(handler).FindEmployeesAsync(new EmployeeLookup(null, null, null), Ct);

        Assert.Equal(new Uri(HrUrl, "api/employees"), Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task Employees_are_read_from_the_hr_json_in_employee_number_order()
    {
        var handler = Replying("""
            [
              {"nik":"K-005","nama":"Agus Setiawan","dept":"Gudang","pendidikan":"SMK","lulusan":"SMK Teknik Mesin, SMKN 1 Cikarang","kota":"Cikarang","tglLahir":"1972-09-30","tglMasuk":"2015-05-18","alamat":"Jl. Flamboyan Gg. 3 No. 2, Cikarang"},
              {"nik":"K-002","nama":"Siti Aminah","dept":"Produksi","lulusan":null,"tglMasuk":null,"alamat":null}
            ]
            """);

        var employees = await CreateSource(handler).FindEmployeesAsync(new EmployeeLookup(null, null, null), Ct);

        // An HR system without the newer fields (pendidikan, kota, tglLahir) still works: they are simply not recorded.
        Employee[] expected =
        [
            new("K-002", "Siti Aminah", "Produksi", null, null, null),
            new("K-005", "Agus Setiawan", "Gudang", "SMK Teknik Mesin, SMKN 1 Cikarang", new DateOnly(2015, 5, 18), "Jl. Flamboyan Gg. 3 No. 2, Cikarang",
                new DateOnly(1972, 9, 30), "Cikarang", "SMK"),
        ];
        Assert.Equal(expected, employees);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[null]")]
    [InlineData("""[{"nama":"Budi Santoso","dept":"Produksi"}]""")]
    [InlineData("""[{"nik":"K-001","nama":"Budi Santoso","dept":"Produksi","tglMasuk":"05-03-2018"}]""")]
    [InlineData("""[{"nik":"K-001","nama":"Budi Santoso","dept":"Produksi","tglLahir":"19-12-1988"}]""")]
    public async Task An_answer_that_is_not_an_employee_list_is_failed(string body)
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(
            () => CreateSource(Replying(body)).FindEmployeesAsync(new EmployeeLookup(null, null, null), Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
    }

    [Fact]
    public async Task An_unreachable_hr_api_is_unavailable_for_employees_too()
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(
            () => CreateSource(FakeHttpMessageHandler.Throwing(new HttpRequestException("refused"))).FindEmployeesAsync(new EmployeeLookup(null, null, null), Ct));

        Assert.Equal(AttendanceSourceError.Unavailable, error.Error);
    }

    // --- Helpers ---

    private const string Empty = """{"total":0,"records":[]}""";

    private static readonly AttendanceLookup AnyLookup = new(null, null, null, December2, December2);

    private static FakeHttpMessageHandler Replying(string body) => FakeHttpMessageHandler.Returning(HttpStatusCode.OK, body);

    private static string Body(params string[] records) => $$"""{"total":{{records.Length}},"records":[{{string.Join(',', records)}}]}""";

    private static string Record(
        string nik = "K-001",
        string date = "2026-12-02",
        string? clockIn = "07:50",
        string? clockOut = "17:00",
        string status = "Hadir") =>
        $$"""{"nik":"{{nik}}","nama":"Budi Santoso","dept":"Produksi","tgl":"{{date}}","in":{{Json(clockIn)}},"out":{{Json(clockOut)}},"status":"{{status}}"}""";

    private static string Json(string? value) => value is null ? "null" : $"\"{value}\"";

    private static HrApiAttendanceSource CreateSource(FakeHttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = HrUrl }, NullLogger<HrApiAttendanceSource>.Instance);
}
