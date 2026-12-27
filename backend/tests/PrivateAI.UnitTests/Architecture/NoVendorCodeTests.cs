using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// A system that comes with a connector file needs no code of its own. Its id, its name or one of its tools appearing in
/// the backend's code, comments included, would mean something was written for it after all.
/// </summary>
public sealed class NoVendorCodeTests
{
    /// <summary>
    /// Attendance is still answered by code, which joins it with the employees; both folders go when it is moved to a
    /// connector file as well. A migration keeps the names the data had when it was written.
    /// </summary>
    private static readonly string[] NotYet = [Path.Combine("PrivateAI.Sources", "Attendance"), Path.Combine("PrivateAI.Infrastructure", "HrApi")];
    private static readonly string Migrations = Path.Combine("PrivateAI.Infrastructure", "Persistence", "Migrations");

    [Fact]
    public void The_backend_has_no_code_that_names_a_connected_system()
    {
        var names = Directory.GetFiles(Path.Combine(Repository.DemoCustomer, "connectors"), "*.json").SelectMany(NamesIn).ToList();

        var naming = Repository.SourceFiles(Repository.BackendSource)
            .Select(file => (Path: Path.GetRelativePath(Repository.BackendSource, file), Text: File.ReadAllText(file)))
            .Where(file => !NotYet.Append(Migrations).Any(folder => file.Path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
            .SelectMany(file => names.Where(name => file.Text.Contains(name, StringComparison.OrdinalIgnoreCase)).Select(name => $"{file.Path}: {name}"))
            .ToList();

        Assert.Superset(new HashSet<string> { "maintenance", "Karyawan", "jumlah_karyawan" }, names.ToHashSet());
        Assert.Empty(naming);
    }

    /// <summary>The id, the label, the picker's name and the tools of a connector file of either type.</summary>
    private static IEnumerable<string> NamesIn(string file)
    {
        var definition = ConnectorFileReader.Read(
            Path.GetFileName(file), File.ReadAllText(file), path => File.ReadAllText(Path.Combine(Repository.DemoCustomer, path)));
        var tools = definition switch
        {
            McpConnectorDefinition mcp => mcp.Tools.Keys,
            RestConnectorDefinition rest => rest.Tools.Names,
            _ => throw new InvalidOperationException($"{definition.Id} is of a type this test does not know."),
        };
        return [definition.Id, definition.Source.Label, definition.Source.Name, .. tools];
    }
}
