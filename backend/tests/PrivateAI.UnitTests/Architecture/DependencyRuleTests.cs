using System.Reflection;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Guards the Clean Architecture dependency rule: inner layers never depend on outer layers,
/// and the adapters (Infrastructure, AI, RAG) never depend on each other. No Private AI project may
/// reference the dummy HR system: like the real one, it is reached over HTTP only.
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

    public static TheoryData<string, string[]> ForbiddenDependencies => new()
    {
        { Domain, [Application, Infrastructure, Ai, Rag, Api, HrSimulator] },
        { Application, [Infrastructure, Ai, Rag, Api, HrSimulator] },
        { Infrastructure, [Ai, Rag, Api, HrSimulator] },
        { Ai, [Infrastructure, Rag, Api, HrSimulator] },
        { Rag, [Infrastructure, Ai, Api, HrSimulator] },
        { Api, [HrSimulator] },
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
