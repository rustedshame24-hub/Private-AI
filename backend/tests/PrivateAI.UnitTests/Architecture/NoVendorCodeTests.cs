using System.Text.RegularExpressions;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// A system that comes with a connector file needs no code of its own. Its id, its name or one of its tools appearing in
/// the code or prompts, comments included, would mean something was written for it after all.
/// </summary>
public sealed class NoVendorCodeTests
{
    /// <summary>A migration keeps the names the data had when it was written.</summary>
    private static readonly string Migrations = Path.Combine("PrivateAI.Infrastructure", "Persistence", "Migrations");

    /// <summary>Words of the web app itself that a system happens to use too: "mati" is how the memory is when it is off.</summary>
    private static readonly string[] OwnWords = ["memory.ts: mati"];

    [Fact]
    public void The_backend_has_no_code_that_names_a_connected_system()
    {
        var names = Definitions().SelectMany(NamesIn).ToList();

        var naming = Repository.SourceFiles(Repository.BackendSource).Concat(Repository.PromptFiles)
            .Select(file => (Path: Path.GetRelativePath(Repository.BackendSource, file), Text: File.ReadAllText(file)))
            .Where(file => !file.Path.StartsWith(Migrations + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .SelectMany(file => names.Where(name => file.Text.Contains(name, StringComparison.OrdinalIgnoreCase)).Select(name => $"{file.Path}: {name}"))
            .ToList();

        Assert.Superset(new HashSet<string> { "maintenance", "Karyawan", "jumlah_karyawan", "attendance", "jumlah_absensi" }, names.ToHashSet());
        Assert.Empty(naming);
    }

    [Fact]
    public void The_web_app_has_no_code_that_names_a_connected_system_or_one_of_its_statuses()
    {
        var names = Definitions().SelectMany(NamesIn).ToList();
        var values = Definitions().SelectMany(ValuesIn).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var files = Repository.FrontendFiles.Select(file => (Name: Path.GetFileName(file), Text: File.ReadAllText(file))).ToList();

        var naming = files.SelectMany(file => names.Where(name => file.Text.Contains(name, StringComparison.OrdinalIgnoreCase))
            .Concat(values.Where(value => IsCompared(value, file.Text)))
            .Select(name => $"{file.Name}: {name}"))
            .Except(OwnWords);

        Assert.Contains("format.ts", files.Select(file => file.Name));
        Assert.Superset(new HashSet<string> { "Hadir", "Cuti", "terbuka", "prioritas tinggi" }, values.ToHashSet());
        Assert.Empty(naming);
    }

    /// <summary>A value is an ordinary word, which a text may have; as a text or a key by itself, code does something with it.</summary>
    private static bool IsCompared(string value, string code) =>
        Regex.IsMatch(code, $"""(?<quote>["'`]){Regex.Escape(value)}\k<quote>|[{'{'},]\s*{Regex.Escape(value)}\s*:""", RegexOptions.IgnoreCase);

    private static IEnumerable<ConnectorDefinition> Definitions() =>
        Directory.GetFiles(Path.Combine(Repository.DemoCustomer, "connectors"), "*.json").Select(file => ConnectorFileReader.Read(
            Path.GetFileName(file), File.ReadAllText(file), path => File.ReadAllText(Path.Combine(Repository.DemoCustomer, path))));

    /// <summary>The id, the label, the picker's name and the tools of a connector file of either type.</summary>
    private static IEnumerable<string> NamesIn(ConnectorDefinition definition)
    {
        var tools = definition switch
        {
            McpConnectorDefinition mcp => mcp.Tools.Keys,
            RestConnectorDefinition rest => rest.Tools.Names,
            _ => throw UnknownType(definition),
        };
        return [definition.Id, definition.Source.Label, definition.Source.Name, .. tools];
    }

    /// <summary>The values that are shown to the user, such as a status: in the users' words where the system has codes for them.</summary>
    private static IEnumerable<string> ValuesIn(ConnectorDefinition definition) => definition switch
    {
        McpConnectorDefinition mcp => mcp.Tools.Values.SelectMany(tool => tool.Words.Values).SelectMany(list => list.Values).SelectMany(known => known.Words),
        RestConnectorDefinition rest => rest.Catalog.Fields.OfType<RestCategoryField>().SelectMany(field => field.KnownValues.Concat(field.Ladder)),
        _ => throw UnknownType(definition),
    };

    private static InvalidOperationException UnknownType(ConnectorDefinition definition) =>
        new($"{definition.Id} is of a type this test does not know.");
}
