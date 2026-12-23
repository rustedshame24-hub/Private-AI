using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.Application.Attendance;
using PrivateAI.Infrastructure.HrApi;
using PrivateAI.UnitTests.AI;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// The HTTP client for the HR system's employees (today the dummy in simulators/HrSimulator/src/HrSimulator): every employee at once, as
/// Private AI keeps them for the day and filters itself. The HR JSON stays inside this adapter.
/// </summary>
public sealed class HrApiEmployeeFeedTests
{
    private static readonly Uri HrUrl = new("http://localhost:5090/");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_employee_is_asked_for_without_filters()
    {
        var handler = Replying("[]");

        await CreateFeed(handler).FetchAllAsync(Ct);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(new Uri(HrUrl, "api/employees"), request.Uri);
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

        var employees = await CreateFeed(handler).FetchAllAsync(Ct);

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
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("""[{"nama":"Budi Santoso","dept":"Produksi"}]""")]
    [InlineData("""[{"nik":"K-001","nama":"Budi Santoso","dept":"Produksi","tglMasuk":"05-03-2018"}]""")]
    [InlineData("""[{"nik":"K-001","nama":"Budi Santoso","dept":"Produksi","tglLahir":"19-12-1988"}]""")]
    public async Task An_answer_that_is_not_an_employee_list_is_failed(string body)
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(() => CreateFeed(Replying(body)).FetchAllAsync(Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
    }

    [Fact]
    public async Task An_unreachable_hr_api_is_unavailable()
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(
            () => CreateFeed(FakeHttpMessageHandler.Throwing(new HttpRequestException("refused"))).FetchAllAsync(Ct));

        Assert.Equal(AttendanceSourceError.Unavailable, error.Error);
    }

    [Fact]
    public async Task An_error_status_is_failed()
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(
            () => CreateFeed(FakeHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, "oops")).FetchAllAsync(Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
        Assert.Contains("HTTP 500", error.Message, StringComparison.Ordinal);
    }

    private static FakeHttpMessageHandler Replying(string body) => FakeHttpMessageHandler.Returning(HttpStatusCode.OK, body);

    private static HrApiEmployeeFeed CreateFeed(FakeHttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = HrUrl }, NullLogger<HrApiEmployeeFeed>.Instance);
}
