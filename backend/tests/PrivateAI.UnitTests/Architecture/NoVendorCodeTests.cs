namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// A system that comes with a connector file needs no code of its own. Its name appearing in the backend's code
/// would mean something was written for it after all.
/// </summary>
public sealed class NoVendorCodeTests
{
    [Fact]
    public void The_backend_has_no_code_that_names_a_connected_system()
    {
        var backend = Repository.BackendSource;
        var folder = Path.Combine(backend, "PrivateAI.API", "Connectors");
        var connectors = (Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : [])
            .Select(file => Path.GetFileNameWithoutExtension(file))
            .ToList();

        var naming = Repository.SourceFiles(backend)
            .Where(file => connectors.Any(id => File.ReadAllText(file).Contains(id, StringComparison.OrdinalIgnoreCase)))
            .Select(file => Path.GetRelativePath(backend, file))
            .ToList();

        Assert.NotEmpty(connectors);
        Assert.Empty(naming);
    }
}
