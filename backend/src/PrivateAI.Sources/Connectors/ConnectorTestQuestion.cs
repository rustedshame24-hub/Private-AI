namespace PrivateAI.Sources.Connectors;

/// <summary>
/// A question of the connector file with the call the model should make for it. Asked only when the connector is checked,
/// never in a chat.
/// </summary>
/// <param name="Question">As a user would type it.</param>
/// <param name="Arguments">What the model must fill in, as text.</param>
public sealed record ConnectorTestQuestion(string Question, string Tool, IReadOnlyDictionary<string, string> Arguments)
{
    /// <summary>Which expected arguments a call lacks or has another value for; empty when all are right.</summary>
    public IReadOnlyList<string> Mistakes(IReadOnlyDictionary<string, string> given)
    {
        ArgumentNullException.ThrowIfNull(given);

        return
        [
            .. Arguments
                .Where(expected => !given.TryGetValue(expected.Key, out var value) || !IsSame(value, expected.Value))
                .Select(expected => given.TryGetValue(expected.Key, out var value)
                    ? $"{expected.Key} is '{value}', expected '{expected.Value}'"
                    : $"{expected.Key} is missing, expected '{expected.Value}'"),
        ];
    }

    /// <summary>
    /// What a call has on top of the expected arguments. Not a mistake of the connector: a small model now and then adds
    /// a period or a chart nobody asked for (measured with llama3.1:8b), and often the answer is still right.
    /// </summary>
    public IReadOnlyList<string> Additions(IReadOnlyDictionary<string, string> given)
    {
        ArgumentNullException.ThrowIfNull(given);

        return
        [
            .. given
                .Where(argument => !Arguments.ContainsKey(argument.Key) && !ToolParameters.IsNothing(argument.Value))
                .Select(argument => $"{argument.Key} '{argument.Value}'"),
        ];
    }

    private static bool IsSame(string given, string expected) =>
        string.Equals(given.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
}
