using Microsoft.Extensions.Configuration;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Configuration;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// The folder with everything that differs per customer. It is read strictly: whatever is wrong stops the start, and
/// one start names all of it, with the file and the line.
/// </summary>
public sealed class CustomerFolderTests : IDisposable
{
    private const string Complete = """
        {
          // Comments are allowed.
          "name": "Pabrik Uji",
          "version": "7",
          "sources": {
            "chat": { "label": "Obrolan" },
            "documents": { "label": "Arsip" },
            "gudang": { "enabled": false }
          },
          "models": {
            "default": "qwen3:8b",
            "allowed": ["qwen3:8b", "llama3.1:8b"],
            "thinkingOff": ["qwen3:8b"]
          },
        }
        """;

    private const string Minimal = """
        {
          "name": "Pabrik Uji",
          "version": "1"
        }
        """;

    // Whether gudang is on is not known while customer.json cannot be read, so its token is then asked for too.
    private static readonly KeyValuePair<string, string?> TokenOfGudang = new("Connectors:gudang:Token", "a-token-for-tests-only");

    private readonly string _contentRoot = Directory.CreateTempSubdirectory("customer-folder-").FullName;

    public CustomerFolderTests()
    {
        Write("customer.json", Complete);
        Write("prompts/system.md", "Kamu asisten pabrik.\n");
        Write("connectors/gudang.json", Connector("gudang"));
    }

    public void Dispose() => Directory.Delete(_contentRoot, recursive: true);

    [Fact]
    public void A_complete_folder_is_read()
    {
        var customer = Load();

        Assert.Equal(("Pabrik Uji", "7", "Kamu asisten pabrik."), (customer.Name, customer.Version, customer.SystemPrompt));
        Assert.Equal([new SourceId("gudang")], customer.Sources.TurnedOff);
        Assert.Equal(("Obrolan", "Arsip"), (customer.Sources.Labels[BuiltInSources.Chat], customer.Sources.Labels[BuiltInSources.Documents]));
        Assert.Equal("qwen3:8b", customer.Models!.Default);
        Assert.Equal(["qwen3:8b", "llama3.1:8b"], customer.Models.Allowed);
        Assert.Equal(["qwen3:8b"], customer.Models.ThinkingOff);
        Assert.Equal("gudang", Assert.Single(customer.Connectors).Id);
    }

    [Fact]
    public void Names_sources_models_and_connectors_may_be_left_out()
    {
        Write("customer.json", Minimal);
        File.Delete(PathOf("connectors/gudang.json"));

        var customer = Load();

        Assert.Empty(customer.Sources.Labels);
        Assert.Empty(customer.Sources.TurnedOff);
        Assert.Null(customer.Models);
        Assert.Empty(customer.Connectors);
    }

    /// <summary>A connector file is enough to have the system; customer.json only says what is different about it.</summary>
    [Fact]
    public void A_connector_is_on_unless_the_customer_turns_it_off()
    {
        Write("customer.json", Complete.Replace("\"gudang\": { \"enabled\": false }", "\"gudang\": { \"label\": \"Logistik\" }", StringComparison.Ordinal));

        var customer = Load(TokenOfGudang);

        Assert.Empty(customer.Sources.TurnedOff);
        Assert.Equal("Logistik", customer.Sources.Labels[new SourceId("gudang")]);
    }

    /// <summary>Nothing asks a system that is off, so its key may be missing; the system may be gone.</summary>
    [Fact]
    public void Only_a_connector_that_is_on_needs_its_token()
    {
        Assert.Single(Load().Connectors);

        Write("customer.json", Complete.Replace("\"gudang\": { \"enabled\": false }", "\"gudang\": { \"enabled\": true }", StringComparison.Ordinal));

        Assert.Contains("'Connectors:gudang:Token'", Assert.Single(Refused().Problems).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_source_that_is_not_there_is_refused_with_those_that_are()
    {
        Write("customer.json", Complete.Replace("\"gudang\": {", "\"gudnag\": {", StringComparison.Ordinal));

        var refused = Assert.Single(Refused(TokenOfGudang).Problems);

        Assert.Equal(("customer.json", 8), (refused.File, refused.Line));
        Assert.Equal(
            "'sources.gudnag' is not a source. There are: chat, documents, and the ids of the files in connectors: gudang.", refused.Message);
    }

    /// <summary>Git may check the file out with other line endings; the model must still get the same text.</summary>
    [Fact]
    public void The_system_prompt_does_not_depend_on_line_endings()
    {
        Write("prompts/system.md", "Baris satu.\r\nBaris dua.\r\n");

        Assert.Equal("Baris satu.\nBaris dua.", Load().SystemPrompt);
    }

    /// <summary>The version is raised by hand, so it may be forgotten; the fingerprint shows it.</summary>
    [Theory]
    [InlineData("customer.json", Minimal)]
    [InlineData("prompts/system.md", "Kamu asisten pabrik!\n")]
    [InlineData("prompts/gudang-instructions.md", "Pakai cek_stok.\n")]
    public void Any_change_in_the_folder_changes_its_fingerprint(string file, string content)
    {
        var before = Load().Fingerprint;

        Write(file, content);

        Assert.Matches("^[0-9a-f]{12}$", before);
        Assert.NotEqual(before, Load(TokenOfGudang).Fingerprint);
    }

    [Fact]
    public void Line_endings_and_hidden_files_do_not_change_the_fingerprint()
    {
        var before = Load().Fingerprint;

        Write("customer.json", Complete.ReplaceLineEndings("\r\n"));
        Write(".idea/workspace.xml", "<x/>");

        Assert.Equal(before, Load().Fingerprint);
    }

    [Theory]
    [InlineData("\"name\": \"Pabrik Uji\"", "\"name\": \" \"", 3, "'name' is required")]
    [InlineData("\"version\": \"7\"", "\"versi\": \"7\"", 4, "'versi' is not a field of this file")]
    [InlineData("\"version\": \"7\"", "\"version\": 7", 4, "'version' has the wrong kind of value")]
    [InlineData("\"version\": \"7\"", "\"version\": \"7\", \"version\": \"8\"", 4, "version")]
    [InlineData("\"label\": \"Obrolan\"", "\"label\": \"\"", 6, "'sources.chat.label' must not be empty")]
    [InlineData("\"chat\": { \"label\"", "\"chat\": { \"enabled\": false, \"label\"", 6, "'sources.chat.enabled' cannot be set")]
    [InlineData("\"gudang\": { \"enabled\": false }", "\"gudang\": { \"enabled\": false, \"nyala\": true }", 8, "'sources.gudang.nyala' is not a field of this file")]
    [InlineData("\"gudang\": {", "\"chat\": {", 8, "Duplicate properties")]
    [InlineData("\"gudang\": { \"enabled\": false }", "\"gudang\": { \"enabled\": \"ya\" }", 8, "'sources.gudang.enabled' has the wrong kind of value")]
    [InlineData("\"default\": \"qwen3:8b\"", "\"default\": \"qwen3:32b\"", 11, "'models.default' must be one of")]
    [InlineData("[\"qwen3:8b\", \"llama3.1:8b\"]", "[]", 12, "'models.allowed' must name at least one model")]
    [InlineData("\"thinkingOff\": [\"qwen3:8b\"]", "\"thinkingOff\": [\"mistral\"]", 13, "'models.thinkingOff' names 'mistral'")]
    [InlineData("\"version\": \"7\",", "\"version\": \"7\"", 5, "not valid JSON")]
    public void A_mistake_is_refused_with_the_file_and_the_line(string original, string replacement, int line, string problem)
    {
        Assert.Contains(original, Complete, StringComparison.Ordinal);
        Write("customer.json", Complete.Replace(original, replacement, StringComparison.Ordinal));

        var refused = Assert.Single(Refused(TokenOfGudang).Problems);

        Assert.Equal(("customer.json", line), (refused.File, refused.Line));
        Assert.Contains(problem, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Everything_that_is_wrong_is_named_at_once()
    {
        Write("customer.json", Complete.Replace("\"Arsip\"", "\"\"", StringComparison.Ordinal).Replace("\"Pabrik Uji\"", "\"\"", StringComparison.Ordinal));
        File.Delete(PathOf("prompts/system.md"));
        File.Delete(PathOf("connectors/gudang.json"));
        Write("connectors/kasir.json", Connector("Kasir"));
        Write("connectors/toko.json", Connector("toko"));

        var error = Refused(new KeyValuePair<string, string?>("Chat:SystemPrompt", "Kamu asisten."));

        Assert.Equal(
            [null, "customer.json", "customer.json", "prompts/system.md", "connectors/kasir.json", null],
            error.Problems.Select(problem => problem.File));
        Assert.All(error.Problems, problem => Assert.Contains($"\n- {problem}", error.Message, StringComparison.Ordinal));
        Assert.Contains("- customer.json, line 7: 'sources.documents.label' must not be empty.", error.Message, StringComparison.Ordinal);
        Assert.Contains("'Connectors:toko:Token'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("customer.json", "The file is missing.")]
    [InlineData("prompts/system.md", "The file is missing.")]
    public void A_missing_file_is_named(string file, string problem)
    {
        File.Delete(PathOf(file));

        Assert.Equal(new ConfigurationProblem(problem, file), Assert.Single(Refused(TokenOfGudang).Problems));
    }

    [Fact]
    public void An_empty_system_prompt_is_refused()
    {
        Write("prompts/system.md", " \n");

        Assert.StartsWith("prompts/system.md: The file is empty.", Assert.Single(Refused().Problems).ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Without_the_setting_there_is_no_start(string? folder)
    {
        var error = Assert.Throws<InvalidConfigurationException>(() => CustomerFolder.Load(Folder(folder), _contentRoot));

        Assert.Contains("'Customer:Folder' is not set", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_that_does_not_exist_is_named_in_full()
    {
        var error = Assert.Throws<InvalidConfigurationException>(() => CustomerFolder.Load(Folder("lain"), _contentRoot));

        Assert.Contains(Path.Combine(_contentRoot, "lain"), error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_folder_can_be_a_full_path() =>
        Assert.Equal("Pabrik Uji", CustomerFolder.Load(Folder(PathOf(string.Empty)), "C:/somewhere/else").Name);

    /// <summary>Left behind in user-secrets or on the server, such a setting would silently no longer count.</summary>
    [Theory]
    [InlineData("Connectors:Folder", "connectors")]
    [InlineData("Chat:SystemPrompt", "prompts/system.md")]
    public void A_setting_that_moved_stops_the_start_and_names_its_new_place(string setting, string newPlace)
    {
        var problem = Assert.Single(Refused(new KeyValuePair<string, string?>(setting, "x")).Problems);

        Assert.Contains($"'{setting}' moved", problem.Message, StringComparison.Ordinal);
        Assert.Contains(newPlace, problem.Message, StringComparison.Ordinal);
    }

    private CustomerSettings Load(params KeyValuePair<string, string?>[] settings) =>
        CustomerFolder.Load(Folder("pelanggan", settings), _contentRoot);

    private InvalidConfigurationException Refused(params KeyValuePair<string, string?>[] settings) =>
        Assert.Throws<InvalidConfigurationException>(() => Load(settings));

    private string PathOf(string file) => Path.Combine(_contentRoot, "pelanggan", file);

    private void Write(string file, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(file))!);
        File.WriteAllText(PathOf(file), content);
    }

    private static string Connector(string id) => $$"""
        {
          "id": "{{id}}",
          "type": "mcp",
          "url": "http://localhost:5096/mcp",
          "source": { "label": "Gudang", "description": "Made up for a test." },
          "tools": { "cek_stok": {} }
        }
        """;

    private static IConfiguration Folder(string? folder, params KeyValuePair<string, string?>[] settings) =>
        new ConfigurationBuilder().AddInMemoryCollection([new("Customer:Folder", folder), .. settings]).Build();
}
