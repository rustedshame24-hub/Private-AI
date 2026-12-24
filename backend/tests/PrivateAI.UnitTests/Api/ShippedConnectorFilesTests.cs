using PrivateAI.Application.Connectors;

namespace PrivateAI.UnitTests.Api;

/// <summary>
/// The connector files that ship with the API can be used: a mistake in one would stop the API at the start.
/// Each is named after its id, which is what <see cref="Architecture.NoVendorCodeTests"/> looks for in the code.
/// </summary>
public sealed class ShippedConnectorFilesTests
{
    public static TheoryData<string> Files =>
        [.. Directory.GetFiles(ConnectorFolder(), "*.json").Select(Path.GetFileName).OfType<string>()];

    [Theory]
    [MemberData(nameof(Files))]
    public void A_shipped_connector_file_can_be_read_and_is_named_after_its_id(string fileName)
    {
        var definition = ConnectorDefinitionReader.Read(fileName, File.ReadAllText(Path.Combine(ConnectorFolder(), fileName)));

        Assert.Equal(Path.GetFileNameWithoutExtension(fileName), definition.Id);
    }

    private static string ConnectorFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PrivateAI.sln")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(
            folder?.FullName ?? throw new InvalidOperationException("PrivateAI.sln was not found above the test output."),
            "backend", "src", "PrivateAI.API", "Connectors");
    }
}
