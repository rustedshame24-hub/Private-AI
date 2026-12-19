using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PrivateAI.Application.Attendance;
using PrivateAI.Infrastructure;
using PrivateAI.Infrastructure.HrApi;
using PrivateAI.UnitTests.AI;

namespace PrivateAI.UnitTests.Infrastructure;

public sealed class HrApiRegistrationTests
{
    private static readonly AttendanceLookup AnyDay = new(null, null, null, new(2026, 12, 2), new(2026, 12, 2));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_hr_api_address_comes_from_the_HrApi_section()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, """{"records":[]}""");
        using var provider = BuildProvider(handler, ("HrApi:BaseUrl", "http://hr.example.internal:8080/"));

        await provider.GetRequiredService<IAttendanceSource>().FindAsync(AnyDay, Ct);

        Assert.Equal("hr.example.internal:8080", Assert.Single(handler.Requests).Uri!.Authority);
    }

    [Fact]
    public async Task Without_settings_the_dummy_hr_api_on_port_5090_is_used()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, """{"records":[]}""");
        using var provider = BuildProvider(handler);

        await provider.GetRequiredService<IAttendanceSource>().FindAsync(AnyDay, Ct);

        Assert.Equal("localhost:5090", Assert.Single(handler.Requests).Uri!.Authority);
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
