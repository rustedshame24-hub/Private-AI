namespace PrivateAI.TestSupport;

/// <summary>Finds folders of the repository from the test output.</summary>
public static class RepositoryFolder
{
    /// <summary>The example customer that ships with the repository: <c>customers/demo</c>.</summary>
    public static string DemoCustomer { get; } = Path.Combine(Root(), "customers", "demo");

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
