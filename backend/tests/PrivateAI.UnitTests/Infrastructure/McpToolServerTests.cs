using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Diagnostics;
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

    /// <summary>
    /// The network client adds the id of the current work to every request, so the request must be sent as part of the
    /// question's work and not of the connection's, which stays open between questions.
    /// </summary>
    [Fact]
    public async Task Each_call_reaches_the_system_with_the_id_of_the_question_it_is_for()
    {
        var sentWith = new ConcurrentQueue<(string? Method, string? TraceId)>();
        await using var server = Server(Vendor(method => sentWith.Enqueue((method, CurrentTrace.Id))), LongTimeout);

        var ids = new List<string?>();
        for (var question = 0; question < 2; question++)
        {
            using var work = CurrentTrace.Begin("question");
            ids.Add(CurrentTrace.Id);
            await server.CallAsync("cek_stok", new Dictionary<string, object?>(), Ct);
        }

        Assert.Equal(ids, sentWith.Where(sent => sent.Method == "tools/call").Select(sent => sent.TraceId));
        Assert.Equal(2, ids.Distinct().Count());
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

    private const int MethodNotFound = -32601; // from JSON-RPC

    /// <summary>A vendor's server with just enough of the protocol to be called.</summary>
    private static FakeHttpMessageHandler Vendor(Action<string?> asked) =>
        new(async (request, cancellationToken) =>
        {
            var body = request.Content is null ? default : await request.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            var method = body.ValueKind == JsonValueKind.Object ? body.GetProperty("method").GetString() : null;
            asked(method);
            if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("id", out var id))
            {
                // A notification, or the client asking for a stream this server does not have.
                return new HttpResponseMessage(request.Method == HttpMethod.Post ? HttpStatusCode.Accepted : HttpStatusCode.MethodNotAllowed);
            }

            object? result = method switch
            {
                "initialize" => new
                {
                    protocolVersion = body.GetProperty("params").GetProperty("protocolVersion").GetString(),
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = "gudang", version = "1" },
                },
                "tools/call" => new { content = new[] { new { type = "text", text = "12 dus" } } },
                _ => null,
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = result is null
                    ? JsonContent.Create(new { jsonrpc = "2.0", id, error = new { code = MethodNotFound, message = "Method not found" } })
                    : JsonContent.Create(new { jsonrpc = "2.0", id, result }),
            };
        });

    private static FakeHttpMessageHandler NeverAnswering() =>
        new(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable: the delay never ends.");
        });

    private static McpConnectorDefinition Definition() =>
        McpConnectorReader.Read("gudang.json", """
            {
              "id": "gudang",
              "type": "mcp",
              "url": "http://gudang.test/mcp",
              "source": { "label": "Gudang", "description": "Made up for a test." },
              "tools": { "cek_stok": {} }
            }
            """);
}
