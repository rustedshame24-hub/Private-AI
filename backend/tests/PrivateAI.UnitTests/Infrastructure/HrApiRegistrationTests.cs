using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PrivateAI.Infrastructure;
using PrivateAI.Infrastructure.HrApi;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Employees;
using PrivateAI.UnitTests.AI;

namespace PrivateAI.UnitTests.Infrastructure;

public sealed class HrApiRegistrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_hr_api_address_comes_from_the_HrApi_section()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, """{"records":[]}""");
        using var provider = BuildProvider(handler, ("HrApi:BaseUrl", "http://hr.example.internal:8080/"));

        await provider.GetRequiredService<IAttendanceFeed>().FetchAsync(new(2026, 12, 1), new(2026, 12, 31), Ct);

        Assert.Equal("hr.example.internal:8080", Assert.Single(handler.Requests).Uri!.Authority);
    }

    [Fact]
    public async Task Without_settings_the_dummy_hr_api_on_port_5090_is_used()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, """{"records":[]}""");
        using var provider = BuildProvider(handler);

        await provider.GetRequiredService<IAttendanceFeed>().FetchAsync(new(2026, 12, 1), new(2026, 12, 31), Ct);

        Assert.Equal("localhost:5090", Assert.Single(handler.Requests).Uri!.Authority);
    }

    [Fact]
    public async Task The_api_key_is_sent_with_every_request()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, "[]");
        using var provider = BuildProvider(handler, ("HrApi:ApiKey", "the-key-of-the-hr-system"));

        await provider.GetRequiredService<IEmployeeFeed>().FetchAllAsync(Ct);

        Assert.Equal("the-key-of-the-hr-system", Assert.Single(Assert.Single(handler.Requests).Headers["X-Api-Key"]));
    }

    [Fact]
    public async Task Without_an_api_key_none_is_sent()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, "[]");
        using var provider = BuildProvider(handler);

        await provider.GetRequiredService<IEmployeeFeed>().FetchAllAsync(Ct);

        Assert.DoesNotContain("X-Api-Key", Assert.Single(handler.Requests).Headers.Keys);
    }

    [Fact]
    public async Task A_refused_api_key_says_which_setting_to_check_and_not_the_key()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.Unauthorized, string.Empty);
        using var provider = BuildProvider(handler, ("HrApi:ApiKey", "the-key-of-the-hr-system"));

        var error = await Assert.ThrowsAsync<AttendanceSourceException>(
            () => provider.GetRequiredService<IEmployeeFeed>().FetchAllAsync(Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
        Assert.Contains("HrApi:ApiKey", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("the-key-of-the-hr-system", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_timeout_outside_the_allowed_range_is_rejected()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, """{"records":[]}""");
        using var provider = BuildProvider(handler, ("HrApi:RequestTimeout", "00:10:00"));

        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<HrApiOptions>>().Value);

        Assert.Contains(nameof(HrApiOptions.RequestTimeout), error.Message, StringComparison.Ordinal);
    }

    private static ServiceProvider BuildProvider(FakeHttpMessageHandler handler, params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)))
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHrAttendanceApi(configuration);
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => handler));
        return services.BuildServiceProvider();
    }
}
