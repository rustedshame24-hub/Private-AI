using System.Net;

namespace HrSimulator.Tests;

/// <summary>Like a real HR system, the dummy only answers a caller that sends its API key.</summary>
public sealed class ApiKeyTests(SimulatorFactory factory) : IClassFixture<SimulatorFactory>
{
    private const string Employees = "/api/employees";
    private const string Attendance = "/api/attendance?from=2026-12-01&to=2026-12-01";
    private const string Summary = "/api/attendance/summary?from=2026-12-01&to=2026-12-31";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Employees)]
    [InlineData(Attendance)]
    [InlineData(Summary)]
    public async Task Without_a_key_every_endpoint_refuses(string path)
    {
        using var response = await GetAsync(path, key: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData("")]
    [InlineData("another-key-0123456789abcdef0123456789ab")]
    [InlineData(SimulatorFactory.Key + "0")]
    public async Task Another_key_is_refused(string key)
    {
        using var response = await GetAsync(Employees, key);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(Employees)]
    [InlineData(Attendance)]
    [InlineData(Summary)]
    public async Task With_the_key_every_endpoint_answers(string path)
    {
        using var response = await GetAsync(path, SimulatorFactory.Key);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string? key)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove(SimulatorFactory.KeyHeader);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (key is not null)
        {
            request.Headers.Add(SimulatorFactory.KeyHeader, key);
        }

        return await client.SendAsync(request, Ct);
    }
}
