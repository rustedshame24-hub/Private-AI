using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PrivateAI.SharedKernel.Configuration;

/// <summary>Reads a configuration file written by hand strictly: a misspelt field is an error, not ignored.</summary>
public static partial class StrictJsonFile
{
    private const string UnknownField = "could not be mapped to any .NET member";
    private const string WrongValue = "could not be converted to";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <param name="name">How the file is named in a problem, such as "connectors/gudang.json".</param>
    /// <typeparam name="T">The file as written, with every value optional, so its reader can name what is missing.</typeparam>
    /// <exception cref="InvalidConfigurationException">The text is not JSON, or does not have the fields of <typeparamref name="T"/>.</exception>
    public static StrictJsonFile<T> Read<T>(string name, string json)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) is { } content
                ? new StrictJsonFile<T>(name, content, LinesOf(Encoding.UTF8.GetBytes(json)))
                : throw new InvalidConfigurationException([new("The file is empty.", name)]);
        }
        catch (JsonException exception)
        {
            // Its line counts from 0.
            throw new InvalidConfigurationException([new(Explain(exception), name, (int?)exception.LineNumber + 1)]);
        }
    }

    private static string Explain(JsonException exception)
    {
        var field = exception.Path is { } path && path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : null;
        return exception.Message switch
        {
            var message when message.Contains(UnknownField, StringComparison.Ordinal) => $"'{field}' is not a field of this file. Check the spelling.",
            var message when message.Contains(WrongValue, StringComparison.Ordinal) && field is not null => $"'{field}' has the wrong kind of value.",
            var message => $"This is not valid JSON. {Position().Replace(message, string.Empty)}",
        };
    }

    // Where in the text, as System.Text.Json adds it; the line is named another way.
    [GeneratedRegex(@"\s*(Path: |LineNumber: ).*$", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Position();

    /// <summary>The line of every field, by its path; the fields of the objects in a list have the list's path.</summary>
    private static Dictionary<string, int> LinesOf(byte[] json)
    {
        var lines = new Dictionary<string, int>(StringComparer.Ordinal);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var parents = new Stack<string>();
        var (field, line, counted) = (string.Empty, 1, 0);
        while (reader.Read())
        {
            var start = (int)reader.TokenStartIndex;
            line += json.AsSpan(counted, start - counted).Count((byte)'\n');
            counted = start;
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    field = parents.Peek().Length == 0 ? reader.GetString()! : $"{parents.Peek()}.{reader.GetString()}";
                    lines.TryAdd(field, line);
                    break;
                case JsonTokenType.StartObject or JsonTokenType.StartArray:
                    parents.Push(field);
                    break;
                case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    field = parents.Pop();
                    break;
                default:
                    break;
            }
        }

        return lines;
    }
}

/// <summary>
/// A configuration file that was read. Its reader checks the content and refuses values by field; every refusal gets
/// the line of that field.
/// </summary>
public sealed class StrictJsonFile<T>
    where T : class
{
    private readonly string _name;
    private readonly Dictionary<string, int> _lines;
    private readonly List<ConfigurationProblem> _problems = [];

    internal StrictJsonFile(string name, T content, Dictionary<string, int> lines) => (_name, Content, _lines) = (name, content, lines);

    public T Content { get; }

    /// <summary>Notes what is wrong with a field; <see cref="ThrowIfRefused"/> reports everything noted.</summary>
    /// <param name="field">Its path, such as "source.label".</param>
    /// <param name="problem">Follows the field's name: "must be 1 to 120."</param>
    public void Refuse(string field, string problem) =>
        _problems.Add(new ConfigurationProblem($"'{field}' {problem}", _name, LineOf(field)));

    /// <exception cref="InvalidConfigurationException">At least one field was refused.</exception>
    public void ThrowIfRefused()
    {
        if (_problems.Count > 0)
        {
            throw new InvalidConfigurationException(_problems);
        }
    }

    /// <summary>The field's line; for one that is missing, the line of what it belongs in.</summary>
    private int? LineOf(string field)
    {
        while (field.Length > 0)
        {
            if (_lines.TryGetValue(field, out var line))
            {
                return line;
            }

            field = field[..Math.Max(0, field.LastIndexOf('.'))];
        }

        return null;
    }
}
