using Microsoft.Extensions.Configuration;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Api;

/// <summary>
/// The example customer that ships with the repository can be used, and is what the laptop starts with. Each connector
/// file is named after its id, which is what <see cref="NoVendorCodeTests"/> looks for in the code.
/// </summary>
public sealed class DemoCustomerTests
{
    private const string SystemPrompt =
        "You are a private AI assistant running entirely on the user's own computer, without internet access. " +
        "Reply in the same language the user writes in. Be clear and concise. If you do not know something, say so instead of guessing.";

    private static readonly string[] ConnectorFileNames =
        [.. Directory.GetFiles(Path.Combine(Repository.DemoCustomer, "connectors"), "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.Ordinal)];

    [Fact]
    public void The_laptop_starts_with_it()
    {
        var api = Path.Combine(Repository.BackendSource, "PrivateAI.API");
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(api, "appsettings.json"))
            .AddJsonFile(Path.Combine(api, "appsettings.Development.json"))
            .AddInMemoryCollection(ConnectorFileNames.Select(id => new KeyValuePair<string, string?>(ConnectorFiles.TokenSetting(id), "a-token-for-tests-only")))
            .Build();

        var customer = CustomerFolder.Load(settings, api);

        Assert.Equal("Demo", customer.Name);
        Assert.Equal(new TimeOnly(8, 0), customer.LateAfter);
        Assert.Null(customer.Models);
        Assert.Empty(customer.Sources.TurnedOff);
        Assert.Equal(
            [("attendance", "Absensi"), ("chat", "Biasa"), ("documents", "Dokumen"), ("employees", "Karyawan")],
            customer.Sources.Labels.Select(label => (label.Key.Value, label.Value)).Order());
        Assert.Equal(ConnectorFileNames, customer.Connectors.Select(connector => connector.Id));
    }

    /// <summary>Every quality measurement so far was made with this text.</summary>
    [Fact]
    public void Its_system_prompt_is_the_measured_one()
    {
        var text = File.ReadAllText(Path.Combine(Repository.DemoCustomer, "prompts", "system.md"));

        Assert.Equal(SystemPrompt, text.Trim());
    }

    /// <summary>On the server a person chooses the folder; a default would start with the wrong customer.</summary>
    [Fact]
    public void Only_the_laptop_has_a_folder_set()
    {
        var api = Path.Combine(Repository.BackendSource, "PrivateAI.API");
        var server = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(api, "appsettings.json"))
            .AddJsonFile(Path.Combine(api, "appsettings.Production.json"))
            .Build();

        Assert.Null(server[CustomerFolder.Setting]);
    }
}
