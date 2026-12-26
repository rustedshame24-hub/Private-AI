using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.AI;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// How the MCP client reports a system it could not ask. The simulator's contract tests cover a system that
/// answers; these cover the network failing under it.
/// </summary>
public sealed class McpToolServerTests
{
    private static readonly Uri Endpoint = new("http://gudang.test/mcp");
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(200);

    // Long enough never to be the reason a test ends, even with the whole suite running in parallel.
    private static readonly TimeSpan LongTimeout = TimeSpan.FromMinutes(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_system_that_does_not_answer_in_time_has_timed_out()
    {
        await using var server = Server(NeverAnswering());

        var error = await Assert.ThrowsAsync<RemoteToolServerException>(() => server.ListToolsAsync(Ct));

        Assert.Equal(RemoteToolServerError.TimedOut, error.Error);
    }

    [Fact]
    public async Task A_system_that_cannot_be_reached_is_unreachable()
    {
        await using var server = Server(FakeHttpMessageHandler.Throwing(new HttpRequestException("No such host is known.")), LongTimeout);

        var error = await Assert.ThrowsAsync<RemoteToolServerException>(() => server.ListToolsAsync(Ct));

        Assert.Equal(RemoteToolServerError.Unreachable, error.Error);
    }

    [Fact]
    public async Task The_callers_own_cancellation_is_passed_on_untouched()
    {
        await using var server = Server(NeverAnswering(), LongTimeout);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(ShortTimeout);

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => server.ListToolsAsync(stop.Token));

        Assert.IsNotType<RemoteToolServerException>(error);
    }

    /// <summary>Another request may give the connection up while this one still waits; this one may then be repeated.</summary>
    [Fact]
    public async Task A_connection_closed_while_waiting_has_failed_and_not_timed_out()
    {
        var server = Server(NeverAnswering(), LongTimeout);
        var waiting = server.ListToolsAsync(Ct);

        await server.DisposeAsync();

        var error = await Assert.ThrowsAsync<RemoteToolServerException>(() => waiting);
        Assert.Equal(RemoteToolServerError.Failed, error.Error);
    }

    /// <summary>Closing says goodbye to a server that keeps sessions; one that hangs or is gone must not hold up the next question.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Closing_does_not_wait_for_a_system_that_hangs_or_is_gone(bool hangs)
    {
        var handler = new FakeHttpMessageHandler(async (request, cancellationToken) =>
        {
            if (request.Method != HttpMethod.Post)
            {
                await (hangs ? Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken) : throw new HttpRequestException("No such host is known."));
            }

            var asked = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement;
            if (!asked.TryGetProperty("id", out var id))
            {
                return new HttpResponseMessage(HttpStatusCode.Accepted);
            }

            var answered = asked.GetProperty("method").GetString() switch
            {
                "initialize" => """ "result":{"protocolVersion":"2025-06-18","capabilities":{"tools":{}},"serverInfo":{"name":"gudang","version":"1"}}""",
                "tools/list" => """ "result":{"tools":[]}""",
                _ => """ "error":{"code":-32601,"message":"Method not found"}""",
            };
            var answer = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"jsonrpc":"2.0","id":{{id.GetRawText()}},{{answered}}}""", Encoding.UTF8, "application/json"),
            };
            answer.Headers.Add("Mcp-Session-Id", "session-1");
            return answer;
        });
        var server = Server(handler, LongTimeout);
        Assert.Empty(await server.ListToolsAsync(Ct));

        await server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.Contains(handler.Requests, request => request.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task The_factory_sends_the_connectors_token_from_the_configuration()
    {
        AuthenticationHeaderValue? sent = null;
        var recording = new FakeHttpMessageHandler((request, _) =>
        {
            sent = request.Headers.Authorization;
            return Task.FromException<HttpResponseMessage>(new HttpRequestException("No such host is known."));
        });
        var services = new ServiceCollection();
        services.AddHttpClient(McpToolServerFactory.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => recording);
        using var provider = services.BuildServiceProvider();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Connectors:gudang:Token", "a-token-for-tests-only")])
            .Build();
        var factory = new McpToolServerFactory(provider.GetRequiredService<IHttpClientFactory>(), configuration, NullLoggerFactory.Instance);

        await using var server = factory.Create(Definition());
        await Assert.ThrowsAsync<RemoteToolServerException>(() => server.ListToolsAsync(Ct));

        Assert.Equal(new AuthenticationHeaderValue("Bearer", "a-token-for-tests-only"), sent);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(true, null, ToolEffect.ReadsData)]
    [InlineData(true, false, ToolEffect.ReadsData)]
    [InlineData(false, null, ToolEffect.ChangesData)]
    [InlineData(false, false, ToolEffect.ChangesData)]
    [InlineData(null, true, ToolEffect.ChangesData)]
    [InlineData(true, true, ToolEffect.ChangesData)]
    public void What_the_vendor_marks_is_read_carefully(bool? readOnly, bool? destructive, ToolEffect? expected) =>
        Assert.Equal(expected, McpToolServer.EffectOf(new ToolAnnotations { ReadOnlyHint = readOnly, DestructiveHint = destructive }));

    private static McpToolServer Server(HttpMessageHandler handler, TimeSpan? timeout = null) =>
        new(new HttpClient(handler), Endpoint, "gudang", timeout ?? ShortTimeout, NullLoggerFactory.Instance);

    private static FakeHttpMessageHandler NeverAnswering() =>
        new(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable: the delay never ends.");
        });

    private static ConnectorDefinition Definition() =>
        ConnectorDefinitionReader.Read("gudang.json", """
            {
              "id": "gudang",
              "type": "mcp",
              "url": "http://gudang.test/mcp",
              "source": { "label": "Gudang", "description": "Made up for a test." },
              "tools": { "cek_stok": {} }
            }
            """);
}
