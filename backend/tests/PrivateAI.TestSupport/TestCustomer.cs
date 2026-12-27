using System.Text.RegularExpressions;

namespace PrivateAI.TestSupport;

/// <summary>
/// A customer folder for one test: the demo customer's settings and system prompt, without its connectors, which need a
/// token (<see cref="WithDemoConnector"/> adds one). Deleted afterwards.
/// </summary>
public sealed partial class TestCustomer : IDisposable
{
    /// <summary>Its version, not the demo customer's: that one goes up with every change of the folder.</summary>
    public const string Version = "test";

    private const string CustomerFile = "customer.json";
    private const string SystemPromptFile = "system.md";

    public TestCustomer()
    {
        Copy(CustomerFile);
        Copy(Path.Combine("prompts", SystemPromptFile));
        var path = Path.Combine(Folder, CustomerFile);
        File.WriteAllText(path, VersionField().Replace(File.ReadAllText(path), $"\"version\": \"{Version}\""));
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

    /// <summary>One of the demo customer's own connectors, with its prompt files.</summary>
    public TestCustomer WithDemoConnector(string id)
    {
        Copy(Path.Combine("connectors", $"{id}.json"));
        foreach (var prompt in Directory.GetFiles(Path.Combine(RepositoryFolder.DemoCustomer, "prompts"), $"{id}-*.md"))
        {
            Copy(Path.Combine("prompts", Path.GetFileName(prompt)));
        }

        return this;
    }

    /// <summary>A text file of the customer, as a connector file names it: "prompts/{fileName}".</summary>
    public TestCustomer WithPrompt(string fileName, string text)
    {
        File.WriteAllText(Path.Combine(Folder, "prompts", fileName), text);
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

    [GeneratedRegex("\"version\": \"[^\"]*\"", RegexOptions.CultureInvariant)]
    private static partial Regex VersionField();
}
