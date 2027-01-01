using System.Reflection;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Guards the Clean Architecture dependency rule: the modules (Chat, Knowledge, Learning, Memory, Sources) and the shared kernel never
/// depend on the adapters or the host, and the adapters (Infrastructure, AI, RAG) never depend on each other. No Private
/// AI project may reference the dummy HR system or the maintenance simulator: like the real ones, they are reached over
/// the network only. The MCP library stays in Infrastructure: the modules know a remote tool server only by its port.
/// Modules reach each other only through a Contracts project, which knows none of the modules; until every module has
/// one, the direct references between them are listed one by one with the stage that removes them
/// (docs/arsitektur/03-hasil-ukur.md, "Rancangan R1a", section 5).
/// </summary>
public sealed class DependencyRuleTests
{
    private const string SharedKernel = "PrivateAI.SharedKernel";
    private const string Chat = "PrivateAI.Chat";
    private const string ChatContracts = "PrivateAI.Chat.Contracts";
    private const string Knowledge = "PrivateAI.Knowledge";
    private const string KnowledgeContracts = "PrivateAI.Knowledge.Contracts";
    private const string Learning = "PrivateAI.Learning";
    private const string Memory = "PrivateAI.Memory";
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
        { SharedKernel, [Chat, ChatContracts, Knowledge, KnowledgeContracts, Learning, Memory, Sources, Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { ChatContracts, [Chat, Knowledge, KnowledgeContracts, Learning, Memory, Sources, Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { KnowledgeContracts, [Chat, ChatContracts, Knowledge, Learning, Memory, Sources, Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Chat, [Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Knowledge, [Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Learning, [Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Memory, [KnowledgeContracts, Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Sources, [Infrastructure, Ai, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Infrastructure, [Ai, Rag, Api, HrSimulator, MaintenanceSimulator] },
        { Ai, [Knowledge, Learning, Memory, Sources, Infrastructure, Rag, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Rag, [Chat, Learning, Sources, Infrastructure, Ai, Api, HrSimulator, MaintenanceSimulator, McpLibrary] },
        { Api, [HrSimulator, MaintenanceSimulator, McpLibrary] },
    };

    private static readonly string[] Modules = [Chat, Knowledge, Learning, Memory, Sources];

    /// <summary>Direct references between modules that are allowed for now, and the stage that removes each.</summary>
    private static readonly Dictionary<(string From, string To), string> TemporaryModuleReferences = new()
    {
    };

    [Theory]
    [MemberData(nameof(ForbiddenDependencies))]
    public void Layer_does_not_reference_forbidden_layers(string layer, string[] forbidden)
    {
        var referenced = ReferencedBy(layer);

        var violations = forbidden.Where(referenced.Contains);

        Assert.Empty(violations);
    }

    [Fact]
    public void Modules_reference_each_other_only_through_the_listed_exceptions()
    {
        var violations = Modules
            .SelectMany(module => ReferencedBy(module).Where(Modules.Contains).Select(referenced => (module, referenced)))
            .Where(reference => !TemporaryModuleReferences.ContainsKey(reference))
            .Select(reference => $"{reference.module} -> {reference.referenced}");

        Assert.Empty(violations);
    }

    /// <summary>A stage that removes a reference must also remove it from the list, so the list never hides a new one.</summary>
    [Fact]
    public void Every_listed_exception_is_still_used()
    {
        var unused = TemporaryModuleReferences
            .Where(exception => !ReferencedBy(exception.Key.From).Contains(exception.Key.To))
            .Select(exception => $"{exception.Key.From} -> {exception.Key.To} ({exception.Value})");

        Assert.Empty(unused);
    }

    private static HashSet<string> ReferencedBy(string project) =>
        Assembly.Load(project)
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
}
