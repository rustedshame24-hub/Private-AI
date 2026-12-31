using Microsoft.Extensions.Configuration;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Infrastructure.Customers;

/// <summary>
/// The folder with everything that differs per customer (ADR-0026): customer.json, prompts/system.md and one file per
/// system in connectors/. It is read once at the start, and every problem in it is named at once. Tokens, passwords and
/// addresses per environment are not in it, so it can be kept in version control.
/// </summary>
public static class CustomerFolder
{
    /// <summary>The setting that names the folder: a full path, or one relative to the API's content root.</summary>
    public const string Setting = "Customer:Folder";

    private const string CustomerFileName = "customer.json";
    private const string SystemPromptName = "prompts/system.md";

    // Settings that were in appsettings before the folder existed. One that is still set somewhere, such as in
    // user-secrets, would silently no longer count.
    private static readonly IReadOnlyList<(string Setting, string NewPlace)> Moved =
    [
        ("Connectors:Folder", $"the folder '{ConnectorFiles.FolderName}'"),
        ("Chat:SystemPrompt", SystemPromptName),
    ];

    /// <exception cref="InvalidConfigurationException">The folder, a file in it, or a connector's token cannot be used.</exception>
    public static CustomerSettings Load(IConfiguration configuration, string contentRoot)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var problems = Moved.Where(moved => configuration[moved.Setting] is not null)
            .Select(moved => new ConfigurationProblem(
                $"'{moved.Setting}' moved to {moved.NewPlace} of the customer folder ({Setting}). Remove it from appsettings, user-secrets and the environment."))
            .ToList();
        if (configuration[Setting] is not { } setting || string.IsNullOrWhiteSpace(setting))
        {
            throw new InvalidConfigurationException(
                [.. problems, new($"'{Setting}' is not set. It names the folder with the customer's configuration; customers/demo is an example.")]);
        }

        var folder = Path.GetFullPath(Path.Combine(contentRoot, setting));
        if (!Directory.Exists(folder))
        {
            throw new InvalidConfigurationException([.. problems, new($"'{Setting}' names a folder that does not exist: {folder}.")]);
        }

        var customer = Collect(problems, () => CustomerFileReader.Read(CustomerFileName, ReadText(folder, CustomerFileName)));
        var systemPrompt = Collect(problems, () => SystemPrompt(folder));
        var connectors = Collect(problems, () => ConnectorFiles.Load(folder, configuration, customer?.Sources.TurnedOff));
        if (customer is not null && connectors is not null)
        {
            problems.AddRange(UnknownSources(customer, connectors));
        }

        return problems.Count == 0
            ? new CustomerSettings(
                customer!.Name, customer.Version, FingerprintOf(folder), systemPrompt!, customer.Sources, customer.Models, connectors!)
            : throw new InvalidConfigurationException(problems);
    }

    /// <summary>Reads one part; its problems are kept, so the next part is still read.</summary>
    private static T? Collect<T>(List<ConfigurationProblem> problems, Func<T> read)
        where T : class
    {
        try
        {
            return read();
        }
        catch (InvalidConfigurationException exception)
        {
            problems.AddRange(exception.Problems);
            return null;
        }
    }

    /// <summary>The ids in customer.json that no source has. A misspelt one would otherwise leave its source on.</summary>
    private static IEnumerable<ConfigurationProblem> UnknownSources(CustomerFile customer, IReadOnlyList<ConnectorDefinition> connectors)
    {
        SourceId[] builtIn = [BuiltInSources.Chat, BuiltInSources.Documents];
        var ids = connectors.Select(connector => connector.Id).ToList();
        return customer.NamedSources
            .Where(named => !ids.Contains(named.Key) && !builtIn.Any(source => source.Value == named.Key))
            .Select(named => new ConfigurationProblem(
                $"'sources.{named.Key}' is not a source. There are: {string.Join(", ", builtIn.Select(source => source.Value))}, and the " +
                $"ids of the files in {ConnectorFiles.FolderName}: {(ids.Count > 0 ? string.Join(", ", ids) : "none")}.",
                CustomerFileName,
                named.Value));
    }

    /// <summary>Of every file in the folder, as a connector file may name any of them; not of an editor's hidden ones.</summary>
    private static string FingerprintOf(string folder) => Fingerprint.Of(
        Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden })
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .Where(name => !name.Split('/').Any(part => part.StartsWith('.')))
            .Select(name => (name, File.ReadAllText(Path.Combine(folder, name)))));

    private static string SystemPrompt(string folder)
    {
        // The same text for the model whatever line endings Git or an editor wrote.
        var text = ReadText(folder, SystemPromptName).ReplaceLineEndings("\n").Trim();
        return text.Length > 0
            ? text
            : throw new InvalidConfigurationException([new("The file is empty. It holds the instructions every conversation starts with.", SystemPromptName)]);
    }

    private static string ReadText(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        return File.Exists(path)
            ? File.ReadAllText(path)
            : throw new InvalidConfigurationException([new("The file is missing.", name)]);
    }
}
