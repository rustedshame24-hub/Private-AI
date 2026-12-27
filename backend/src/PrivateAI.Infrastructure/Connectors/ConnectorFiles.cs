using Microsoft.Extensions.Configuration;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Infrastructure.Connectors;

/// <summary>
/// The folder 'connectors' of the customer's folder: one JSON file per system, read once at the start. The token is never in a file: it comes from
/// the configuration (user-secrets or an environment variable), and so may the address, per environment.
/// </summary>
public static class ConnectorFiles
{
    /// <summary>The folder in the customer's folder.</summary>
    public const string FolderName = "connectors";

    private const string FilePattern = "*.json";

    /// <summary>The configuration key of a connector's token.</summary>
    public static string TokenSetting(string connectorId) => $"Connectors:{connectorId}:Token";

    /// <summary>The configuration key that overrides a connector file's address.</summary>
    public static string UrlSetting(string connectorId) => $"Connectors:{connectorId}:Url";

    /// <summary>Every connector file of the folder, in file name order; none when the folder is missing.</summary>
    /// <param name="turnedOff">The systems nothing will ask: they need no token.</param>
    /// <exception cref="InvalidConfigurationException">
    /// A file, an address or a token cannot be used, or two files share an id; every problem of every file is named.
    /// </exception>
    public static IReadOnlyList<ConnectorDefinition> Load(
        string customerFolder, IConfiguration configuration, IReadOnlySet<SourceId>? turnedOff = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var folder = Path.Combine(customerFolder, FolderName);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var definitions = new List<ConnectorDefinition>();
        var problems = new List<ConfigurationProblem>();
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(folder, FilePattern).Order(StringComparer.Ordinal))
        {
            var name = $"{FolderName}/{Path.GetFileName(file)}";
            try
            {
                var definition = ConnectorFileReader.Read(name, File.ReadAllText(file), PromptFile);
                if (files.TryAdd(definition.Id, name))
                {
                    definitions.Add(Configured(definition, configuration, needsToken: IsOn(definition) && definition.NeedsToken, problems));
                }
                else
                {
                    problems.Add(new($"The id '{definition.Id}' is already used by {files[definition.Id]}. Each system needs its own id.", name));
                }
            }
            catch (InvalidConfigurationException exception)
            {
                problems.AddRange(exception.Problems);
            }
        }

        return problems.Count == 0 ? definitions : throw new InvalidConfigurationException(problems);

        bool IsOn(ConnectorDefinition definition) => turnedOff?.Contains(definition.SourceId) != true;

        string? PromptFile(string path) =>
            Path.Combine(customerFolder, path) is var file && File.Exists(file) ? File.ReadAllText(file) : null;
    }

    /// <summary>The definition with the address of this environment; what the configuration lacks is added to the problems.</summary>
    private static ConnectorDefinition Configured(
        ConnectorDefinition definition, IConfiguration configuration, bool needsToken, List<ConfigurationProblem> problems)
    {
        if (needsToken && string.IsNullOrWhiteSpace(configuration[TokenSetting(definition.Id)]))
        {
            problems.Add(new(
                $"Connector '{definition.Id}' has no token. Set '{TokenSetting(definition.Id)}' in user-secrets or as an " +
                "environment variable; for local development run scripts/set-connector-secrets.ps1."));
        }

        if (configuration[UrlSetting(definition.Id)] is not { Length: > 0 } url)
        {
            return definition;
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps))
        {
            return definition with { Url = address };
        }

        problems.Add(new($"'{UrlSetting(definition.Id)}' must be a full http or https address, such as http://localhost:5095/mcp."));
        return definition;
    }
}
