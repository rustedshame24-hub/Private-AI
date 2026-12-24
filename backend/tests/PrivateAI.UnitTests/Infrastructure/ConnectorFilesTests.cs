using Microsoft.Extensions.Configuration;
using PrivateAI.Application.Connectors;
using PrivateAI.Infrastructure.Connectors;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// The connector folder: one JSON file per system. The address may differ per environment, the token always comes
/// from the configuration, and a folder that cannot be used stops the start instead of failing in a chat.
/// </summary>
public sealed class ConnectorFilesTests : IDisposable
{
    private const string Folder = "Connectors";
    private const string TestToken = "a-token-for-tests-only";

    private readonly string _contentRoot = Directory.CreateTempSubdirectory("connector-files-").FullName;

    public void Dispose() => Directory.Delete(_contentRoot, recursive: true);

    [Fact]
    public void Every_json_file_of_the_folder_is_a_connector()
    {
        Write("toko.json", File("toko", "http://localhost:5097/mcp"));
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));
        Write("notes.txt", "not a connector");

        var definitions = ConnectorFiles.Load(Folder, _contentRoot, Configuration(Tokens("gudang", "toko")));

        Assert.Equal(["gudang", "toko"], definitions.Select(definition => definition.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("NoSuchFolder")]
    public void A_missing_or_blank_folder_means_no_connectors(string? folder)
    {
        var definitions = ConnectorFiles.Load(folder, _contentRoot, Configuration());

        Assert.Empty(definitions);
    }

    [Fact]
    public void A_folder_can_be_given_as_a_full_path()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));

        var definitions = ConnectorFiles.Load(Path.Combine(_contentRoot, Folder), "C:/somewhere/else", Configuration(Tokens("gudang")));

        Assert.Equal("gudang", Assert.Single(definitions).Id);
    }

    [Fact]
    public void The_address_can_be_set_per_environment()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));
        var settings = Tokens("gudang").Append(new("Connectors:gudang:Url", "http://gudang.internal:8080/mcp"));

        var definition = Assert.Single(ConnectorFiles.Load(Folder, _contentRoot, Configuration(settings)));

        Assert.Equal(new Uri("http://gudang.internal:8080/mcp"), definition.Url);
    }

    [Fact]
    public void An_address_from_the_configuration_that_is_not_one_stops_the_start()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));
        var settings = Tokens("gudang").Append(new("Connectors:gudang:Url", "gudang.internal"));

        var error = Assert.Throws<ConnectorConfigurationException>(
            () => ConnectorFiles.Load(Folder, _contentRoot, Configuration(settings)));

        Assert.Contains("Connectors:gudang:Url", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_connector_without_a_token_stops_the_start()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));

        var error = Assert.Throws<ConnectorConfigurationException>(
            () => ConnectorFiles.Load(Folder, _contentRoot, Configuration([new("Connectors:gudang:Token", " ")])));

        Assert.Contains("Connectors:gudang:Token", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_files_with_the_same_id_stop_the_start()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));
        Write("gudang-copy.json", File("gudang", "http://localhost:5098/mcp"));

        var error = Assert.Throws<ConnectorConfigurationException>(
            () => ConnectorFiles.Load(Folder, _contentRoot, Configuration(Tokens("gudang"))));

        Assert.Contains("gudang.json", error.Message, StringComparison.Ordinal);
        Assert.Contains("gudang-copy.json", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_that_cannot_be_used_stops_the_start_and_is_named()
    {
        Write("gudang.json", "{ \"id\": \"gudang\" }");

        var error = Assert.Throws<ConnectorConfigurationException>(
            () => ConnectorFiles.Load(Folder, _contentRoot, Configuration(Tokens("gudang"))));

        Assert.Contains("gudang.json", error.Message, StringComparison.Ordinal);
    }

    private void Write(string fileName, string content)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_contentRoot, Folder));
        System.IO.File.WriteAllText(Path.Combine(folder.FullName, fileName), content);
    }

    private static string File(string id, string url) => $$"""
        {
          "id": "{{id}}",
          "type": "mcp",
          "url": "{{url}}",
          "source": { "label": "{{id}}", "description": "Made up for a test." },
          "tools": { "cek_stok": {} }
        }
        """;

    private static IEnumerable<KeyValuePair<string, string?>> Tokens(params string[] ids) =>
        ids.Select(id => new KeyValuePair<string, string?>($"Connectors:{id}:Token", TestToken));

    private static IConfiguration Configuration(IEnumerable<KeyValuePair<string, string?>>? settings = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings ?? []).Build();
}
