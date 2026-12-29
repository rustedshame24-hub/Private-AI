namespace PrivateAI.Sources.Connectors;

/// <summary>
/// How questions about the data of a connected system are worded, to tell a follow-up from a new question (ADR-0031). Everything
/// here comes from the connector file.
/// </summary>
/// <param name="Data">
/// What the users call the data itself, such as "pesanan" and "barang". A message that names one is a question of its own;
/// without these words the user is asked more often which they mean.
/// </param>
public sealed record ConnectorQuestionWords(IReadOnlyList<string> Data)
{
    /// <summary>
    /// How a question says that it is about all of the data, such as "semua pesanan"; <c>null</c> to say it with the word the
    /// earlier question has for the data.
    /// </summary>
    public string? Everything { get; init; }

    /// <summary>What can be asked about the data or counted by, such as "rak" and "pemasok": no condition by itself.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>Words of a question that is about everyone, so a code of an earlier question is not meant: "siapa".</summary>
    public IReadOnlyList<string> AboutEveryone { get; init; } = [];

    /// <summary>Whether the system cannot be asked without a period.</summary>
    public bool NeedsPeriod { get; init; }

    /// <summary>Whether a month without a year is the next one, as it is for what comes back every year.</summary>
    public bool LooksAhead { get; init; }
}
