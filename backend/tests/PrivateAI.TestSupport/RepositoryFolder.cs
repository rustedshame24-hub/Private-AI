namespace PrivateAI.TestSupport;

/// <summary>Finds folders of the repository from the test output.</summary>
public static class RepositoryFolder
{
    /// <summary>The example customer that ships with the repository: <c>customers/demo</c>.</summary>
    public static string DemoCustomer { get; } = Path.Combine(Root(), "customers", "demo");

    /// <summary>The API as the web app knows it; its types are made from this.</summary>
    public static string OpenApiDocument { get; } = Path.Combine(Root(), "frontend", "private-ai-web", "openapi.json");

    /// <summary>Where the quality tests write their results; not in git.</summary>
    public static string QualityResults { get; } = Path.Combine(Root(), ".cache", "quality-results");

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
