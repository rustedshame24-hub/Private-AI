using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using PrivateAI.API.Sources;
using PrivateAI.SharedKernel.Diagnostics;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application;
using PrivateAI.UnitTests.Application.Connectors.Rest;

namespace PrivateAI.UnitTests.Api;

/// <summary>
/// At the start every connector is reached once and its state is written to the log, so an administrator sees which
/// tools are offered and, for the others, why not and which fingerprint to pin. The health check reports the same state.
/// </summary>
public sealed class ConnectorStartupTests
{
    private static readonly RemoteTool Pinned = Tool("cek_stok");
    private static readonly RemoteTool NotPinned = Tool("barang_masuk");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_connected_system_is_logged_with_its_offered_tools_and_why_the_others_are_not()
    {
        await using var registry = Registry(new FakeToolServer { Tools = [Pinned, NotPinned] });
        var logger = new RecordingLogger();

        await RunAsync(registry, logger);

        Assert.Contains((LogLevel.Information, "Connector gudang (Gudang): connected, 1 of 2 tools offered"), logger.Lines);
        var notPinned = Assert.Single(logger.Lines, line => line.Message.Contains("barang_masuk", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, notPinned.Level);
        Assert.Contains("Not pinned yet", notPinned.Message, StringComparison.Ordinal);
        Assert.Contains(ToolDefinitionHash.Compute(NotPinned), notPinned.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_system_that_cannot_be_reached_is_logged_and_does_not_stop_the_start()
    {
        await using var registry = Registry(new FakeToolServer { Failure = new RemoteToolServerException(RemoteToolServerError.Unreachable, "Down.") });
        var logger = new RecordingLogger();

        await RunAsync(registry, logger);

        var line = Assert.Single(logger.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.StartsWith("Connector gudang (Gudang): not connected", line.Message, StringComparison.Ordinal);
    }

    /// <summary>No request is behind it, so without an id of its own its lines could not be told from others.</summary>
    [Fact]
    public async Task Everything_done_at_the_start_is_logged_with_one_id()
    {
        await using var registry = Registry(new FakeToolServer { Tools = [Pinned, NotPinned] });
        var logger = new RecordingLogger();

        await RunAsync(registry, logger);

        Assert.Equal(2, logger.TraceIds.Count);
        Assert.NotNull(Assert.Single(logger.TraceIds.Distinct()));
    }

    [Fact]
    public async Task Without_connectors_nothing_is_logged()
    {
        await using var registry = TestConnectors.Registry([], new FakeRowFeed(), TimeProvider.System);
        var logger = new RecordingLogger();

        await RunAsync(registry, logger);

        Assert.Empty(logger.Lines);
    }

    [Fact]
    public async Task Health_is_healthy_without_connectors()
    {
        await using var registry = TestConnectors.Registry([], new FakeRowFeed(), TimeProvider.System);

        var result = await new ConnectorsHealthCheck(registry).CheckHealthAsync(new HealthCheckContext(), Ct);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Health_is_healthy_when_every_connector_is_connected()
    {
        await using var registry = Registry(new FakeToolServer { Tools = [Pinned] });
        await registry.ConnectAllAsync(Ct);

        var result = await new ConnectorsHealthCheck(registry).CheckHealthAsync(new HealthCheckContext(), Ct);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Health_is_degraded_and_names_a_connector_that_is_not_connected()
    {
        await using var registry = Registry(new FakeToolServer { Tools = [Pinned] });

        var result = await new ConnectorsHealthCheck(registry).CheckHealthAsync(new HealthCheckContext(), Ct);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Equal("Not connected: gudang.", result.Description);
    }

    private static async Task RunAsync(ConnectorRegistry registry, RecordingLogger logger)
    {
        using var startup = new ConnectorStartup(registry, logger);
        await startup.StartAsync(Ct);
        await startup.ExecuteTask!;
    }

    private static ConnectorRegistry Registry(FakeToolServer server) =>
        TestConnectors.Registry([Definition()], new FakeToolServerFactory(server), TimeProvider.System);

    private static McpConnectorDefinition Definition() =>
        McpConnectorReader.Read("gudang.json", $$"""
            {
              "id": "gudang",
              "type": "mcp",
              "url": "http://gudang.test/mcp",
              "source": { "label": "Gudang", "description": "Made up for a test." },
              "tools": { "cek_stok": { "sha256": "{{ToolDefinitionHash.Compute(Pinned)}}" }, "barang_masuk": {} }
            }
            """);

    private static RemoteTool Tool(string name) =>
        new(name, $"The {name} tool.", JsonDocument.Parse("""{"type":"object"}""").RootElement.Clone(), OutputSchema: null);

    private sealed class RecordingLogger : ILogger<ConnectorStartup>
    {
        public List<(LogLevel Level, string Message)> Lines { get; } = [];

        /// <summary>The id each line was written with.</summary>
        public List<string?> TraceIds { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Lines.Add((logLevel, formatter(state, exception)));
            TraceIds.Add(CurrentTrace.Id);
        }
    }
}
