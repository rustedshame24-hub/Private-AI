using System.Reflection;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Guards the Clean Architecture dependency rule: inner layers never depend on outer layers,
/// and the adapters (Infrastructure, AI, RAG) never depend on each other.
/// </summary>
public sealed class DependencyRuleTests
{
    private const string Domain = "PrivateAI.Domain";
    private const string Application = "PrivateAI.Application";
    private const string Infrastructure = "PrivateAI.Infrastructure";
    private const string Ai = "PrivateAI.AI";
    private const string Rag = "PrivateAI.RAG";
    private const string Api = "PrivateAI.API";

    public static TheoryData<string, string[]> ForbiddenDependencies => new()
    {
        { Domain, [Application, Infrastructure, Ai, Rag, Api] },
        { Application, [Infrastructure, Ai, Rag, Api] },
        { Infrastructure, [Ai, Rag, Api] },
        { Ai, [Infrastructure, Rag, Api] },
        { Rag, [Infrastructure, Ai, Api] },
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
