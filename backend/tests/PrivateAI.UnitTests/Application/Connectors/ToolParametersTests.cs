using System.Text.Json;
using PrivateAI.Application.Connectors;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>
/// A remote tool's parameters both ways: from its JSON schema to parameters the model fills in as text, and from
/// that text to the typed values the remote system expects.
/// </summary>
public sealed class ToolParametersTests
{
    private const string Flat = """
        {
          "type": "object",
          "properties": {
            "item": { "type": "string", "description": "Item name." },
            "qty": { "type": "integer", "description": "How many." },
            "price": { "type": "number" },
            "urgent": { "type": "boolean" },
            "status": { "type": "string", "enum": ["open", "done"], "description": "Order status." }
          },
          "required": ["item"]
        }
        """;

    [Fact]
    public void Flat_parameters_are_read_in_order_with_their_kind_and_whether_they_are_required()
    {
        var parameters = Read(Flat);

        Assert.Equal(
            [
                ("item", ConnectorParameterKind.Text, true),
                ("qty", ConnectorParameterKind.WholeNumber, false),
                ("price", ConnectorParameterKind.Number, false),
                ("urgent", ConnectorParameterKind.TrueOrFalse, false),
                ("status", ConnectorParameterKind.Text, false),
            ],
            parameters.Select(parameter => (parameter.Name, parameter.Kind, parameter.Required)));
        Assert.Equal("Item name.", parameters[0].Description);
    }

    [Fact]
    public void An_optional_value_written_as_a_type_or_null_is_its_type()
    {
        var parameter = Assert.Single(Read("""{"type":"object","properties":{"overdue":{"type":["boolean","null"],"default":null}}}"""));

        Assert.Equal(ConnectorParameterKind.TrueOrFalse, parameter.Kind);
        Assert.False(parameter.Required);
    }

    [Fact]
    public void An_enum_gives_the_allowed_values()
    {
        Assert.Equal(["open", "done"], Read(Flat).Single(parameter => parameter.Name == "status").AllowedValues);
    }

    [Theory]
    [InlineData("""{"type":"object","properties":{"filter":{"type":"object"}}}""")]
    [InlineData("""{"type":"object","properties":{"filter":{"type":"array","items":{"type":"string"}}}}""")]
    [InlineData("""{"type":"object","properties":{"filter":{"anyOf":[{"type":"string"},{"type":"integer"}]}}}""")]
    [InlineData("""{"type":"object","properties":{"filter":{"type":["string","integer"]}}}""")]
    public void A_nested_or_mixed_parameter_makes_the_tool_unusable_and_is_named(string schema)
    {
        var (parameters, unsupported) = ToolParameters.Read(Element(schema));

        Assert.Null(parameters);
        Assert.Contains("'filter'", unsupported, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tool_without_parameters_is_fine()
    {
        Assert.Empty(Read("""{"type":"object"}"""));
    }

    [Fact]
    public void The_model_sees_the_vendors_description_and_what_kind_of_value_to_write()
    {
        var parameters = Read(Flat);

        Assert.Equal(
            [
                "Item name.",
                "How many. A whole number.",
                "A number.",
                "true or false.",
                "Order status. One of: open, done.",
            ],
            parameters.Select(parameter => ToolParameters.ToChatParameter(parameter).Description));
        Assert.True(ToolParameters.ToChatParameter(parameters[0]).Required);
    }

    [Fact]
    public void Text_arguments_become_typed_values()
    {
        var (arguments, problem) = ToolParameters.Convert(
            Read(Flat), Given(("item", " kardus "), ("qty", "12"), ("price", "1.5"), ("urgent", "TRUE"), ("status", "OPEN")));

        Assert.Null(problem);
        Assert.Equal(
            new Dictionary<string, object?> { ["item"] = "kardus", ["qty"] = 12L, ["price"] = 1.5, ["urgent"] = true, ["status"] = "open" },
            arguments);
    }

    [Fact]
    public void Blank_arguments_are_left_out()
    {
        var (arguments, _) = ToolParameters.Convert(Read(Flat), Given(("item", "kardus"), ("qty", "  ")));

        Assert.Equal(["item"], arguments!.Keys);
    }

    [Theory]
    [InlineData("None")]
    [InlineData("null")]
    [InlineData("n/a")]
    [InlineData(" - ")]
    public void A_placeholder_the_model_fills_in_is_left_out(string placeholder)
    {
        var (arguments, problem) = ToolParameters.Convert(
            Read(Flat), Given(("item", "kardus"), ("qty", placeholder), ("status", placeholder), ("urgent", placeholder)));

        Assert.Null(problem);
        Assert.Equal(["item"], arguments!.Keys);
    }

    [Fact]
    public void An_unknown_argument_that_gives_no_value_is_ignored()
    {
        var (arguments, problem) = ToolParameters.Convert(Read(Flat), Given(("item", "kardus"), ("machine", "None")));

        Assert.Null(problem);
        Assert.Equal(["item"], arguments!.Keys);
    }

    [Fact]
    public void A_placeholder_for_a_required_argument_is_refused_as_missing()
    {
        var (arguments, problem) = ToolParameters.Convert(Read(Flat), Given(("item", "None")));

        Assert.Null(arguments);
        Assert.Contains("'item' is required", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void An_allowed_value_that_looks_like_a_placeholder_is_kept()
    {
        var schema = """{"type":"object","properties":{"filter":{"type":"string","enum":["none","all"]}}}""";

        var (arguments, _) = ToolParameters.Convert(Read(schema), Given(("filter", "none")));

        Assert.Equal("none", arguments!["filter"]);
    }

    [Theory]
    [InlineData("item", "", "'item' is required")]
    [InlineData("qty", "banyak", "'banyak' is not a valid value of 'qty'")]
    [InlineData("status", "libur", "Use one of: open, done")]
    [InlineData("machine", "M-01", "There is no argument 'machine'")]
    public void A_wrong_argument_is_refused_with_a_reason(string name, string value, string reason)
    {
        var given = name == "item" ? Given(("item", value)) : Given(("item", "kardus"), (name, value));

        var (arguments, problem) = ToolParameters.Convert(Read(Flat), given);

        Assert.Null(arguments);
        Assert.Contains(reason, problem, StringComparison.Ordinal);
    }

    private static IReadOnlyList<ConnectorParameter> Read(string schema) =>
        ToolParameters.Read(Element(schema)).Parameters ?? throw new InvalidOperationException("Unsupported schema.");

    private static Dictionary<string, string> Given(params (string Name, string Value)[] arguments) =>
        arguments.ToDictionary(argument => argument.Name, argument => argument.Value);

    private static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();
}
