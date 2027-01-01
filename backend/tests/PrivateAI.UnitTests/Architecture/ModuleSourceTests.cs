using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Rules inside the modules that project references cannot express, checked by reading the source
/// (docs/arsitektur/03-hasil-ukur.md, "Rancangan R1a", section 5).
/// </summary>
public sealed partial class ModuleSourceTests
{
    private const string MediatorInterfaces = "Mediator.Abstractions";

    /// <summary>The modules split into Domain and Application folders.</summary>
    public static TheoryData<string> LayeredModules => new() { "PrivateAI.Chat", "PrivateAI.Knowledge", "PrivateAI.Learning", "PrivateAI.Memory" };

    public static TheoryData<string> Modules => new()
    {
        "PrivateAI.SharedKernel", "PrivateAI.Chat", "PrivateAI.Chat.Contracts", "PrivateAI.Knowledge", "PrivateAI.Knowledge.Contracts",
        "PrivateAI.Learning", "PrivateAI.Memory", "PrivateAI.Sources",
    };

    /// <summary>
    /// Entities and their rules know nothing of the use cases around them. Both folders are in one project, so the
    /// compiler cannot stop it. Reading the source is enough: C# reaches another namespace only through a using
    /// directive or a full name, and both spell the namespace out.
    /// </summary>
    [Theory]
    [MemberData(nameof(LayeredModules))]
    public void Domain_code_does_not_use_application_code(string module)
    {
        var domain = Path.Combine(Repository.BackendSource, module, "Domain");

        var violations = Repository.SourceFiles(domain)
            .Where(file => ApplicationNamespace().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(Repository.BackendSource, file))
            .ToList();

        Assert.NotEmpty(Repository.SourceFiles(domain));
        Assert.Empty(violations);
    }

    /// <summary>
    /// Modules hold the business rules; libraries belong to the adapters. The mediator's interfaces are the one
    /// exception: they are what makes a class a command, a query or a handler (ADR-0023).
    /// </summary>
    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_installs_no_package_but_the_mediator_interfaces(string module)
    {
        var project = XDocument.Load(Path.Combine(Repository.BackendSource, module, $"{module}.csproj"));

        var packages = project.Descendants("PackageReference").Select(package => (string?)package.Attribute("Include"));

        Assert.DoesNotContain(packages, package => package != MediatorInterfaces);
    }

    [GeneratedRegex(@"\bPrivateAI\.\w+\.Application\b")]
    private static partial Regex ApplicationNamespace();
}
