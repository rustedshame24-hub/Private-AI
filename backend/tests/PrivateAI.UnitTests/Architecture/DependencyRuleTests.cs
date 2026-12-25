using System.Reflection;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Guards the Clean Architecture dependency rule: the modules (Chat, Knowledge, Sources) and the shared kernel never
/// depend on the adapters or the host, and the adapters (Infrastructure, AI, RAG) never depend on each other. No Private
/// AI project may reference the dummy HR system or the maintenance simulator: like the real ones, they are reached over
/// the network only. The MCP library stays in Infrastructure: the modules know a remote tool server only by its port.
/// </summary>
public sealed class DependencyRuleTests
{
    private const string SharedKernel = "PrivateAI.SharedKernel";
    private const string Chat = "PrivateAI.Chat";
    private const string Knowledge = "PrivateAI.Knowledge";
    private const string Sources = "PrivateAI.Sources";
    private const string Infrastructure = "PrivateAI.Infrastructure";
    private const string Ai = "PrivateAI.AI";
    private const string Rag = "PrivateAI.RAG";
    private const string Api = "PrivateAI.API";
    private const string HrSimulator = "HrSimulator";
    private const string MaintenanceSimulator = "MaintenanceSimulator";
    private const string McpLibrary = "ModelContextProtocol.Core";

    public static TheoryData<string, string[]> ForbiddenDependencies => new()
    {
        { SharedKernel, [Chat, Knowledge, Sources, Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Chat, [Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Knowledge, [Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Sources, [Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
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
