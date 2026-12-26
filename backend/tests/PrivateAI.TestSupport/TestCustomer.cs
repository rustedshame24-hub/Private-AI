namespace PrivateAI.TestSupport;

/// <summary>
/// A customer folder for one test: the demo customer's settings and system prompt, without its connectors, which need a
/// token tests do not have. Deleted afterwards.
/// </summary>
public sealed class TestCustomer : IDisposable
{
    private const string CustomerFile = "customer.json";
    private const string SystemPromptFile = "system.md";

    public TestCustomer()
    {
        Copy(CustomerFile);
        Copy(Path.Combine("prompts", SystemPromptFile));
    }

    public string Folder { get; } = Directory.CreateTempSubdirectory("customer-").FullName;

    /// <summary>Changes the text of customer.json; the original must be there, so a test cannot quietly test nothing.</summary>
    public TestCustomer With(string original, string replacement)
    {
        var path = Path.Combine(Folder, CustomerFile);
        var text = File.ReadAllText(path);
        if (!text.Contains(original, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{CustomerFile} of the demo customer has no '{original}'.");
        }

        File.WriteAllText(path, text.Replace(original, replacement, StringComparison.Ordinal));
        return this;
    }

    public TestCustomer WithConnector(string fileName, string json)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Folder, "connectors"));
        File.WriteAllText(Path.Combine(folder.FullName, fileName), json);
        return this;
    }

    /// <remarks>May be called more than once: a test host disposes twice.</remarks>
    public void Dispose()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }

    private void Copy(string file)
    {
        var target = Path.Combine(Folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(Path.Combine(RepositoryFolder.DemoCustomer, file), target);
    }
}
