using System.Net;
using Microsoft.Extensions.Options;
using PrivateAI.Chat.Domain;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// The browser UI (Next.js on http://localhost:3000) calls the API on another port, so the browser
/// asks the API first (a CORS "preflight"). Only the configured origin may get an answer it can read.
/// No database is needed: these requests never reach a query.
/// </summary>
public sealed class CorsTests
{
    private const string ChatUi = "http://localhost:3000";

    // Never connected to: CORS and startup validation run before any query.
    private const string UnusedConnectionString = "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused";

    private static readonly GenerationStats Stats =
        new(promptTokens: 1, completionTokens: 1, duration: TimeSpan.FromSeconds(1));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("POST", "/api/chat")]
    [InlineData("DELETE", "/api/conversations/0195f3d2-0000-7000-8000-000000000000")]
    [InlineData("PUT", "/api/conversations/0195f3d2-0000-7000-8000-000000000000/messages/0195f3d2-0000-7000-8000-000000000001/rating")]
    [InlineData("POST", "/api/knowledge/search")]
    [InlineData("DELETE", "/api/knowledge/documents/0195f3d2-0000-7000-8000-000000000000")]
    public async Task Preflight_from_the_chat_ui_is_allowed(string method, string path)
    {
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await client.SendAsync(Preflight(path, ChatUi, method), Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(ChatUi, AllowedOrigin(response));
    }

    [Fact]
    public async Task Preflight_from_another_website_gets_no_permission()
    {
        await using var api = CreateApi();
        using var client = api.CreateClient();

        using var response = await client.SendAsync(Preflight("/api/chat", "http://evil.example", "POST"), Ct);

        Assert.Null(AllowedOrigin(response));
    }

    [Fact]
    public async Task Preflight_announces_only_the_methods_and_header_the_ui_uses()
    {
        await using var api = CreateApi();
        using var client = api.CreateClient();

        // The server announces what is allowed; the browser itself blocks anything else (e.g. PATCH).
        using var response = await client.SendAsync(Preflight("/api/chat", ChatUi, "PATCH"), Ct);

        Assert.Equal(["DELETE", "GET", "POST", "PUT"], HeaderList(response, "Access-Control-Allow-Methods"));
        Assert.Equal(["Content-Type"], HeaderList(response, "Access-Control-Allow-Headers"));
    }

    [Fact]
    public async Task Response_to_the_chat_ui_says_which_origin_may_read_it()
    {
        await using var api = CreateApi();
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/models");
        request.Headers.Add("Origin", ChatUi);

        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ChatUi, AllowedOrigin(response));
        // A browser hides every other header from a page of another origin.
        Assert.Equal(["X-Trace-Id"], HeaderList(response, "Access-Control-Expose-Headers"));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("localhost:3000")]
    [InlineData("http://localhost:3000/chat")]
    [InlineData("ftp://localhost:3000")]
    public async Task Api_refuses_to_start_with_an_unsafe_or_malformed_origin(string origin)
    {
        await using var api = CreateApi(new Dictionary<string, string?> { ["Cors:AllowedOrigins:0"] = origin });

        var error = Assert.Throws<OptionsValidationException>(() => api.CreateClient());

        Assert.Contains(origin, error.Message, StringComparison.Ordinal);
    }

    private static ApiTestHost CreateApi(IReadOnlyDictionary<string, string?>? settings = null) =>
        new(UnusedConnectionString, ScriptedChatModel.Replying(Stats, "x"), settings);

    private static HttpRequestMessage Preflight(string path, string origin, string method)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "content-type");
        return request;
    }

    private static string[] HeaderList(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values)
            ? [.. values.SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries)).Order(StringComparer.Ordinal)]
            : [];

    private static string? AllowedOrigin(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) ? values.Single() : null;
}
