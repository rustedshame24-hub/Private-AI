using System.Reflection;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Guards the Clean Architecture dependency rule: inner layers never depend on outer layers,
/// and the two adapters (Infrastructure, AI) never depend on each other.
/// </summary>
public sealed class DependencyRuleTests
{
    private const string Domain = "PrivateAI.Domain";
    private const string Application = "PrivateAI.Application";
    private const string Infrastructure = "PrivateAI.Infrastructure";
    private const string Ai = "PrivateAI.AI";
    private const string Api = "PrivateAI.API";

    public static TheoryData<string, string[]> ForbiddenDependencies => new()
    {
        { Domain, [Application, Infrastructure, Ai, Api] },
        { Application, [Infrastructure, Ai, Api] },
        { Infrastructure, [Ai, Api] },
        { Ai, [Infrastructure, Api] },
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
