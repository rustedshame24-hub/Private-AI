using System.Globalization;
using System.Text.Json;
using PrivateAI.Application.Querying;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Application.Connectors;

/// <summary>The kind of value a remote tool's parameter takes.</summary>
public enum ConnectorParameterKind
{
    Text,
    WholeNumber,
    Number,
    TrueOrFalse,
}

/// <summary>One parameter of a remote tool, as its JSON schema defines it.</summary>
/// <param name="AllowedValues">The only values it takes (its schema's enum); empty when any value of its kind will do.</param>
public sealed record ConnectorParameter(
    string Name, ConnectorParameterKind Kind, string Description, bool Required, IReadOnlyList<string> AllowedValues);

/// <summary>
/// A remote tool's parameters, both ways. Its JSON schema becomes parameters the model fills in as text (every
/// tool argument in this application is text), and the model's text becomes the typed values the remote system
/// expects. Only flat parameters are supported: text, a whole number, a number, true or false, or one of a list.
/// </summary>
public static class ToolParameters
{
    /// <summary>The parameters of an input schema, in its order; <c>null</c> with the reason when one is not flat.</summary>
    public static (IReadOnlyList<ConnectorParameter>? Parameters, string? Unsupported) Read(JsonElement inputSchema)
    {
        if (inputSchema.ValueKind != JsonValueKind.Object)
        {
            return (null, "Its parameter schema is not a JSON object.");
        }

        if (!inputSchema.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
        {
            return ([], null);
        }

        var required = inputSchema.TryGetProperty("required", out var names) && names.ValueKind == JsonValueKind.Array
            ? names.EnumerateArray().Where(name => name.ValueKind == JsonValueKind.String).Select(name => name.GetString()!).ToHashSet(StringComparer.Ordinal)
            : [];
        var parameters = new List<ConnectorParameter>();
        foreach (var property in properties.EnumerateObject())
        {
            if (Kind(property.Value) is not { } kind)
            {
                return (null, $"Parameter '{property.Name}' is not text, a number, true/false or one of a list; only flat parameters are supported.");
            }

            var description = property.Value.TryGetProperty("description", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString()!.Trim()
                : string.Empty;
            List<string> allowed = property.Value.TryGetProperty("enum", out var values) && values.ValueKind == JsonValueKind.Array
                ? [.. values.EnumerateArray().Select(value => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText())]
                : [];
            parameters.Add(new ConnectorParameter(property.Name, kind, description, required.Contains(property.Name), allowed));
        }

        return (parameters, null);
    }

    /// <summary>The parameter as the model sees it: the vendor's description and what kind of value to write.</summary>
    public static ChatToolParameter ToChatParameter(ConnectorParameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        var hint = parameter.AllowedValues.Count > 0
            ? $"One of: {string.Join(", ", parameter.AllowedValues)}."
            : parameter.Kind switch
            {
                ConnectorParameterKind.WholeNumber => "A whole number.",
                ConnectorParameterKind.Number => "A number.",
                ConnectorParameterKind.TrueOrFalse => "true or false.",
                _ => string.Empty,
            };
        return new ChatToolParameter(parameter.Name, $"{parameter.Description} {hint}".Trim(), parameter.Required);
    }

    /// <summary>
    /// The model's text arguments as the typed values the remote system expects. Blank arguments, and the placeholders
    /// a small model fills in for an argument nobody asked for ("None", "null", "-"), are left out. A wrong one refuses
    /// the whole call with a reason the model can act on; nothing reaches the remote system then.
    /// </summary>
    public static (IReadOnlyDictionary<string, object?>? Arguments, string? Problem) Convert(
        IReadOnlyList<ConnectorParameter> parameters, IReadOnlyDictionary<string, string> given)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(given);

        if (given.FirstOrDefault(argument => parameters.All(parameter => parameter.Name != argument.Key) && !IsNothing(argument.Value)).Key is { } unknown)
        {
            return (null, $"There is no argument '{unknown}'. The arguments are: {string.Join(", ", parameters.Select(parameter => parameter.Name))}.");
        }

        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var parameter in parameters)
        {
            var text = given.TryGetValue(parameter.Name, out var value) ? value.Trim() : string.Empty;
            if (IsNothing(text) && !parameter.AllowedValues.Contains(text, StringComparer.OrdinalIgnoreCase))
            {
                if (parameter.Required)
                {
                    return (null, $"The argument '{parameter.Name}' is required.");
                }

                continue;
            }

            if (Typed(parameter, text) is not { } typed)
            {
                return (null, Refusal(parameter, text));
            }

            arguments[parameter.Name] = typed;
        }

        return (arguments, null);
    }

    /// <summary>Blank, or a placeholder that gives no value; the same words the attendance and employee tools drop.</summary>
    internal static bool IsNothing(string text) => string.IsNullOrWhiteSpace(text) || QueryText.IsPlaceholder(text);

    private static ConnectorParameterKind? Kind(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!schema.TryGetProperty("type", out var type))
        {
            return schema.TryGetProperty("enum", out _) ? ConnectorParameterKind.Text : null;
        }

        // "string", or ["string", "null"] for an optional value.
        string?[] names = type.ValueKind switch
        {
            JsonValueKind.String => [type.GetString()],
            JsonValueKind.Array => [.. type.EnumerateArray().Select(name => name.GetString()).Where(name => name != "null")],
            _ => [],
        };
        return names is [var single]
            ? single switch
            {
                "string" => ConnectorParameterKind.Text,
                "integer" => ConnectorParameterKind.WholeNumber,
                "number" => ConnectorParameterKind.Number,
                "boolean" => ConnectorParameterKind.TrueOrFalse,
                _ => null,
            }
            : null;
    }

    private static object? Typed(ConnectorParameter parameter, string text)
    {
        if (parameter.AllowedValues.Count > 0)
        {
            return parameter.AllowedValues.FirstOrDefault(allowed => allowed.Equals(text, StringComparison.OrdinalIgnoreCase));
        }

        return parameter.Kind switch
        {
            ConnectorParameterKind.WholeNumber => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole) ? whole : null,
            ConnectorParameterKind.Number => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null,
            ConnectorParameterKind.TrueOrFalse => bool.TryParse(text, out var flag) ? flag : null,
            _ => text,
        };
    }

    private static string Refusal(ConnectorParameter parameter, string text) =>
        parameter.AllowedValues.Count > 0
            ? $"'{text}' is not a value of '{parameter.Name}'. Use one of: {string.Join(", ", parameter.AllowedValues)}."
            : $"'{text}' is not a valid value of '{parameter.Name}': {ToChatParameter(parameter).Description}";
}
