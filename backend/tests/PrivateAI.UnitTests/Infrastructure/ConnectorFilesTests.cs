using Microsoft.Extensions.Configuration;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.Application.Connectors.Rest;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// The folder "connectors" of a customer: one JSON file per system. The address may differ per environment, the token always comes
/// from the configuration, and a folder that cannot be used stops the start instead of failing in a chat.
/// </summary>
public sealed class ConnectorFilesTests : IDisposable
{
    private const string TestToken = "a-token-for-tests-only";

    private readonly string _folder = Directory.CreateTempSubdirectory("customer-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Every_json_file_of_the_folder_is_a_connector()
    {
        Write("toko.json", File("toko", "http://localhost:5097/mcp"));
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));
        Write("notes.txt", "not a connector");

        var definitions = ConnectorFiles.Load(_folder, Configuration(Tokens("gudang", "toko")));

        Assert.Equal(["gudang", "toko"], definitions.Select(definition => definition.Id));
    }

    [Fact]
    public void A_missing_folder_means_no_connectors() =>
        Assert.Empty(ConnectorFiles.Load(Path.Combine(_folder, "NoSuchFolder"), Configuration()));

    [Fact]
    public void The_address_can_be_set_per_environment()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));
        var settings = Tokens("gudang").Append(new("Connectors:gudang:Url", "http://gudang.internal:8080/mcp"));

        var definition = Assert.Single(ConnectorFiles.Load(_folder, Configuration(settings)));

        Assert.Equal(new Uri("http://gudang.internal:8080/mcp"), definition.Url);
    }

    [Fact]
    public void An_address_from_the_configuration_that_is_not_one_stops_the_start()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));
        var settings = Tokens("gudang").Append(new("Connectors:gudang:Url", "gudang.internal"));

        var error = Assert.Throws<InvalidConfigurationException>(
            () => ConnectorFiles.Load(_folder, Configuration(settings)));

        Assert.Contains("Connectors:gudang:Url", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_connector_without_a_token_stops_the_start()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));

        var error = Assert.Throws<InvalidConfigurationException>(
            () => ConnectorFiles.Load(_folder, Configuration([new("Connectors:gudang:Token", " ")])));

        Assert.Contains("Connectors:gudang:Token", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_files_with_the_same_id_stop_the_start()
    {
        Write("gudang.json", File("gudang", "http://localhost:5096/mcp"));
        Write("gudang-copy.json", File("gudang", "http://localhost:5098/mcp"));

        var error = Assert.Throws<InvalidConfigurationException>(
            () => ConnectorFiles.Load(_folder, Configuration(Tokens("gudang"))));

        Assert.Contains("gudang.json", error.Message, StringComparison.Ordinal);
        Assert.Contains("gudang-copy.json", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_that_cannot_be_used_stops_the_start_and_is_named()
    {
        Write("gudang.json", "{ \"id\": \"gudang\" }");

        var error = Assert.Throws<InvalidConfigurationException>(
            () => ConnectorFiles.Load(_folder, Configuration(Tokens("gudang"))));

        Assert.Contains("gudang.json", error.Message, StringComparison.Ordinal);
    }

    /// <summary>One start is enough to see everything that has to be repaired.</summary>
    [Fact]
    public void The_problems_of_every_file_are_named_at_once()
    {
        Write("gudang.json", "{ \"id\": \"gudang\" }");
        Write("kasir.json", File("kasir", "http://localhost:5096/mcp"));
        Write("toko.json", "{ \"idd\": \"toko\" }");

        var error = Assert.Throws<InvalidConfigurationException>(() => ConnectorFiles.Load(_folder, Configuration()));

        Assert.Contains("gudang.json: 'type' must be 'mcp' or 'rest'.", error.Message, StringComparison.Ordinal);
        Assert.Contains("'Connectors:kasir:Token'", error.Message, StringComparison.Ordinal);
        Assert.Contains("toko.json, line 1: 'idd' is not a field of this file.", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The model's texts are files of the customer's folder, next to the folder with the connectors.</summary>
    [Fact]
    public void A_system_with_a_REST_API_is_read_with_the_prompt_files_it_names()
    {
        Write("gudang.json", WarehouseFile.Complete);
        Write("toko.json", File("toko", "http://localhost:5097/mcp"));
        WritePrompts();
        var settings = Tokens("gudang", "toko").Append(new("Connectors:gudang:Url", "http://gudang.internal:8080/"));

        var definitions = ConnectorFiles.Load(_folder, Configuration(settings));

        Assert.Equal([("gudang", "rest"), ("toko", "mcp")], definitions.Select(definition => (definition.Id, definition.Type)));
        var warehouse = Assert.IsType<RestConnectorDefinition>(definitions[0]);
        Assert.Equal(WarehouseFile.Help, warehouse.Tools.Help.Text);
        Assert.Equal(new Uri("http://gudang.internal:8080/"), warehouse.Url);
    }

    [Fact]
    public void A_missing_prompt_file_stops_the_start_with_the_line_that_names_it()
    {
        Write("gudang.json", WarehouseFile.Complete);

        var error = Assert.Throws<InvalidConfigurationException>(() => ConnectorFiles.Load(_folder, Configuration(Tokens("gudang"))));

        Assert.Contains(error.Problems, problem => problem.ToString().StartsWith("connectors/gudang.json, line ", StringComparison.Ordinal)
            && problem.ToString().Contains("'prompts/gudang-help.md', which is missing or empty", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_a_system_that_asks_for_a_key_needs_one()
    {
        Write("gudang.json", WarehouseFile.Complete);
        WritePrompts();

        var error = Assert.Throws<InvalidConfigurationException>(() => ConnectorFiles.Load(_folder, Configuration()));
        Assert.Contains("'Connectors:gudang:Token'", error.Message, StringComparison.Ordinal);

        Write("gudang.json", WarehouseFile.With("\"auth\": { \"type\": \"apiKey\", \"header\": \"X-Api-Key\" },", string.Empty));

        Assert.Single(ConnectorFiles.Load(_folder, Configuration()));
    }

    private void WritePrompts()
    {
        var prompts = Directory.CreateDirectory(Path.Combine(_folder, "prompts")).FullName;
        System.IO.File.WriteAllText(Path.Combine(prompts, "gudang-instructions.md"), WarehouseFile.Instructions);
        System.IO.File.WriteAllText(Path.Combine(prompts, "gudang-help.md"), WarehouseFile.Help);
    }

    private void Write(string fileName, string content) =>
        System.IO.File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "connectors")).FullName, fileName), content);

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
