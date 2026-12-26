using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>How the call a model made is compared with the one its connector file expects.</summary>
public sealed class ConnectorTestQuestionTests
{
    private static readonly ConnectorTestQuestion LowStock = new(
        "kardus yang stoknya tinggal sedikit?", "cek_stok", new Dictionary<string, string> { ["barang"] = "kardus", ["sedikit"] = "true" });

    [Theory]
    [InlineData("kardus", "true")]
    [InlineData(" Kardus ", "True")]
    public void The_expected_arguments_match_whatever_their_case(string item, string low) =>
        Assert.Empty(LowStock.Mistakes(new Dictionary<string, string> { ["barang"] = item, ["sedikit"] = low }));

    [Fact]
    public void A_missing_and_a_wrong_argument_are_both_named()
    {
        var mistakes = LowStock.Mistakes(new Dictionary<string, string> { ["barang"] = "lakban" });

        Assert.Equal(["barang is 'lakban', expected 'kardus'", "sedikit is missing, expected 'true'"], mistakes);
    }

    [Fact]
    public void An_argument_nobody_expected_is_named_but_is_no_mistake()
    {
        var given = new Dictionary<string, string> { ["barang"] = "kardus", ["sedikit"] = "true", ["rak"] = "R1" };

        Assert.Empty(LowStock.Mistakes(given));
        Assert.Equal(["rak 'R1'"], LowStock.Additions(given));
    }

    /// <summary>The system never gets such a value either (<see cref="ToolParameters"/>).</summary>
    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("None")]
    public void An_argument_filled_with_nothing_counts_as_left_out(string nothing) =>
        Assert.Empty(LowStock.Additions(new Dictionary<string, string> { ["barang"] = "kardus", ["sedikit"] = "true", ["rak"] = nothing }));
}
