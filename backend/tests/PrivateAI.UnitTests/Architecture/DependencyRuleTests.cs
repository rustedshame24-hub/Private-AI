using System.Reflection;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Guards the Clean Architecture dependency rule: inner layers never depend on outer layers,
/// and the adapters (Infrastructure, AI, RAG) never depend on each other. No Private AI project may
/// reference the dummy HR system or the maintenance simulator: like the real ones, they are reached over the network
/// only. The MCP library stays in Infrastructure: the inner layers know a remote tool server only by its port.
/// </summary>
public sealed class DependencyRuleTests
{
    private const string Domain = "PrivateAI.Domain";
    private const string Application = "PrivateAI.Application";
    private const string Infrastructure = "PrivateAI.Infrastructure";
    private const string Ai = "PrivateAI.AI";
    private const string Rag = "PrivateAI.RAG";
    private const string Api = "PrivateAI.API";
    private const string HrSimulator = "HrSimulator";
    private const string MaintenanceSimulator = "MaintenanceSimulator";
    private const string McpLibrary = "ModelContextProtocol.Core";

    public static TheoryData<string, string[]> ForbiddenDependencies => new()
    {
        { Domain, [Application, Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Application, [Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Infrastructure, [Ai, Rag, Api, HrSimulator, MaintenanceSimulator] },
        { Ai, [Infrastructure, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Rag, [Infrastructure, Ai, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Api, [HrSimulator, MaintenanceSimulator, McpLibrary] },
    };

    [Theory]
    [MemberData(nameof(ForbiddenDependencies))]
    public void Layer_does_not_reference_forbidden_layers(string layer, string[] forbidden)
    {
        var referenced = Assembly.Load(layer)
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToHashSet(StringComparer.Ordinal);

        var violations = forbidden.Where(referenced.Contains);

        Assert.Empty(violations);
    }
}
