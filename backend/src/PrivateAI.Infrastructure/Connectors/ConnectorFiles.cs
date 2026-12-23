using Microsoft.Extensions.Configuration;
using PrivateAI.Application.Connectors;

namespace PrivateAI.Infrastructure.Connectors;

/// <summary>
/// The connector folder: one JSON file per system, read once at the start. The token is never in a file: it comes from
/// the configuration (user-secrets or an environment variable), and so may the address, per environment.
/// </summary>
public static class ConnectorFiles
{
    private const string FilePattern = "*.json";

    /// <summary>The configuration key of a connector's token.</summary>
    public static string TokenSetting(string connectorId) => $"Connectors:{connectorId}:Token";

    /// <summary>The configuration key that overrides a connector file's address.</summary>
    public static string UrlSetting(string connectorId) => $"Connectors:{connectorId}:Url";

    /// <summary>Every connector file of the folder, in file name order; none when the folder is blank or missing.</summary>
    /// <param name="folder">The folder; relative to <paramref name="contentRoot"/> unless it is a full path.</param>
    /// <exception cref="ConnectorConfigurationException">A file, an address or a token cannot be used, or two files share an id.</exception>
    public static IReadOnlyList<ConnectorDefinition> Load(string? folder, string contentRoot, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (string.IsNullOrWhiteSpace(folder))
        {
            return [];
        }

        var path = Path.Combine(contentRoot, folder);
        if (!Directory.Exists(path))
        {
            return [];
        }

        var definitions = new List<ConnectorDefinition>();
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(path, FilePattern).Order(StringComparer.Ordinal))
        {
            var fileName = Path.GetFileName(file);
            var definition = Configured(ConnectorDefinitionReader.Read(fileName, File.ReadAllText(file)), configuration);
            if (!files.TryAdd(definition.Id, fileName))
            {
                throw new ConnectorConfigurationException(
                    $"Connector files '{files[definition.Id]}' and '{fileName}' both have the id '{definition.Id}'. Each system needs its own id.");
            }

            definitions.Add(definition);
        }

        return definitions;
    }

    private static ConnectorDefinition Configured(ConnectorDefinition definition, IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration[TokenSetting(definition.Id)]))
        {
            throw new ConnectorConfigurationException(
                $"Connector '{definition.Id}' has no token. Set '{TokenSetting(definition.Id)}' in user-secrets or as an " +
                $"environment variable; for local development run scripts/set-connector-secrets.ps1.");
        }

        if (configuration[UrlSetting(definition.Id)] is not { Length: > 0 } url)
        {
            return definition;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
        {
            throw new ConnectorConfigurationException(
                $"'{UrlSetting(definition.Id)}' must be a full http or https address, such as http://localhost:5095/mcp.");
        }

        return definition with { Url = address };
    }
}
