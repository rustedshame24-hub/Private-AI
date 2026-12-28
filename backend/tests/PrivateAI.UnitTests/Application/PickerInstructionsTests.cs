using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// The documents' rule names the data of the other sources, which it does not know: every source says what its data is
/// called, in its connector file.
/// </summary>
public sealed class PickerInstructionsTests
{
    private const string Rule = "even for a topic not listed above.";

    [Theory]
    [InlineData(new string[0], Rule)]
    [InlineData(new[] { "stock data" }, $"{Rule} A similar passage alone does not make stock data dokumen.")]
    [InlineData(new[] { "stock data", "orders" }, $"{Rule} A similar passage alone does not make stock data or orders dokumen.")]
    [InlineData(new[] { "stock data", "orders", "suppliers" }, $"{Rule} A similar passage alone does not make stock data, orders or suppliers dokumen.")]
    public void The_documents_rule_names_the_data_of_the_offered_sources(string[] dataNames, string expected) =>
        Assert.EndsWith(expected, DocumentsRule([.. dataNames.Select((name, index) => Connector($"sistem-{index}", name, order: 10 + index))]), StringComparison.Ordinal);

    [Fact]
    public void They_are_named_in_the_order_of_the_choices_and_one_without_a_name_is_left_out() =>
        Assert.EndsWith(
            " does not make stock data or orders dokumen.",
            DocumentsRule([Connector("pesanan", "orders", order: 20), Connector("toko", dataName: null, order: 15), Connector("gudang", "stock data", order: 10)]),
            StringComparison.Ordinal);

    private static string DocumentsRule(IReadOnlyList<IAnswerSource> connectors)
    {
        IAnswerSource[] offered = [.. connectors, new DocumentsSource(new FixedDocuments(ready: true, []), new ChatOptions()), new ChatSource()];

        return Assert.Single(PickerInstructions.Write("sumber", offered, offered).Split('\n'), line => line.Contains(Rule, StringComparison.Ordinal)).TrimEnd('\r');
    }

    private static ConnectorAnswerSource Connector(string id, string? dataName, int order) =>
        new(new ConnectorSource(id, id, "Made up for a test.", []) { DataName = dataName, Order = order }, (_, _) => Task.FromResult<IChatToolbox?>(null));
}
