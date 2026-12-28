namespace PrivateAI.UnitTests.Architecture;

/// <summary>Finds the repository's source files from the test output, for the tests that read them.</summary>
internal static class Repository
{
    private static readonly string ObjFolder = $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}";
    private static readonly string BinFolder = $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}";

    /// <summary>The backend's production projects: <c>backend/src</c>.</summary>
    public static string BackendSource { get; } = Path.Combine(Root(), "backend", "src");

    /// <summary>The example customer: <c>customers/demo</c>.</summary>
    public static string DemoCustomer { get; } = Path.Combine(Root(), "customers", "demo");

    /// <summary>The project of these tests.</summary>
    public static string UnitTests { get; } = Path.Combine(Root(), "backend", "tests", "PrivateAI.UnitTests");

    /// <summary>The guide for connector files, whose example is tried by a test.</summary>
    public static string ConnectorGuide { get; } = Path.Combine(Root(), "docs", "panduan", "02-connector-mcp.md");

    /// <summary>The C# files under <paramref name="folder"/>, without build output.</summary>
    public static IEnumerable<string> SourceFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains(ObjFolder, StringComparison.Ordinal) && !file.Contains(BinFolder, StringComparison.Ordinal));

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PrivateAI.sln")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("PrivateAI.sln was not found above the test output.");
    }
}
