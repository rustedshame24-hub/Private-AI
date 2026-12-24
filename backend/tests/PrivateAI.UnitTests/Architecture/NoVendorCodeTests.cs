namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// A system that comes with a connector file needs no code of its own. Its name appearing in the backend's code
/// would mean something was written for it after all.
/// </summary>
public sealed class NoVendorCodeTests
{
    private static readonly string ObjFolder = $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}";
    private static readonly string BinFolder = $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}";

    [Fact]
    public void The_backend_has_no_code_that_names_a_connected_system()
    {
        var backend = Path.Combine(RepositoryRoot(), "backend", "src");
        var folder = Path.Combine(backend, "PrivateAI.API", "Connectors");
        var connectors = (Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : [])
            .Select(file => Path.GetFileNameWithoutExtension(file))
            .ToList();

        var naming = Directory.EnumerateFiles(backend, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains(ObjFolder, StringComparison.Ordinal) && !file.Contains(BinFolder, StringComparison.Ordinal))
            .Where(file => connectors.Any(id => File.ReadAllText(file).Contains(id, StringComparison.OrdinalIgnoreCase)))
            .Select(file => Path.GetRelativePath(backend, file))
            .ToList();

        Assert.NotEmpty(connectors);
        Assert.Empty(naming);
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PrivateAI.sln")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("PrivateAI.sln was not found above the test output.");
    }
}
