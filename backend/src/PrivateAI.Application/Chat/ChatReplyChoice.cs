namespace PrivateAI.Application.Chat;

/// <summary>
/// Makes the model choose instead of write: the reply is a JSON object whose only property, <see cref="Field"/>,
/// holds one of <see cref="Values"/>, for example <c>{"sumber": "absensi"}</c>. The model server holds the model to it
/// while it writes, so the reply cannot name anything else; the caller still checks it.
/// </summary>
public sealed record ChatReplyChoice
{
    public ChatReplyChoice(string field, IReadOnlyList<string> values)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0)
        {
            throw new ArgumentException("A choice needs at least one value.", nameof(values));
        }

        if (values.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Every value of a choice needs text.", nameof(values));
        }

        Field = field;
        Values = values;
    }

    /// <summary>Name of the one property in the reply, for example "sumber".</summary>
    public string Field { get; }

    /// <summary>The values the model may choose from.</summary>
    public IReadOnlyList<string> Values { get; }
}
