using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Rules inside the modules that project references cannot express, checked by reading the source
/// (docs/arsitektur/03-hasil-ukur.md, "Rancangan R1a", section 5).
/// </summary>
public sealed partial class ModuleSourceTests
{
    /// <summary>The modules split into Domain and Application folders.</summary>
    public static TheoryData<string> LayeredModules => new() { "PrivateAI.Chat", "PrivateAI.Knowledge" };

    public static TheoryData<string> Modules => new()
    {
        "PrivateAI.SharedKernel", "PrivateAI.Chat", "PrivateAI.Knowledge", "PrivateAI.Sources",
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
    /// Modules hold the business rules; libraries belong to the adapters. A package a module does need (the mediator
    /// abstractions in R1b) is allowed here by name.
    /// </summary>
    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_installs_no_packages(string module)
    {
        var project = XDocument.Load(Path.Combine(Repository.BackendSource, module, $"{module}.csproj"));

        var packages = project.Descendants("PackageReference").Select(package => (string?)package.Attribute("Include"));

        Assert.Empty(packages);
    }

    [GeneratedRegex(@"\bPrivateAI\.\w+\.Application\b")]
    private static partial Regex ApplicationNamespace();
}
