namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// The names the API uses for answer sources, in requests ("source") and in replies. A connector's name is its id,
/// which its file sets.
/// </summary>
public static class AnswerSourceNames
{
    /// <summary>Lets the model choose the answer source.</summary>
    public const string Auto = "auto";

    private static readonly Dictionary<AnswerSource, string> Names = new()
    {
        [AnswerSource.Chat] = "chat",
        [AnswerSource.Documents] = "documents",
        [AnswerSource.Attendance] = "attendance",
        [AnswerSource.Employees] = "employees",
    };

    /// <summary>
    /// The names the answer source picker's model replies with for the built-in sources. A connector's id must not be
    /// one of them, nor one of <see cref="All"/>.
    /// </summary>
    public static IReadOnlyDictionary<AnswerSource, string> PickerLabels { get; } = new Dictionary<AnswerSource, string>
    {
        [AnswerSource.Chat] = "biasa",
        [AnswerSource.Documents] = "dokumen",
        [AnswerSource.Attendance] = "absensi",
        [AnswerSource.Employees] = "karyawan",
    };

    /// <summary>Every name a request may use, <see cref="Auto"/> first.</summary>
    public static IReadOnlyList<string> All { get; } = [Auto, .. Names.Values];

    /// <param name="connectorId">Which connector, when <paramref name="source"/> is <see cref="AnswerSource.Connector"/>.</param>
    public static string Of(AnswerSource source, string? connectorId = null) =>
        source == AnswerSource.Connector
            ? connectorId ?? throw new ArgumentException("A connector answer source needs its connector id.", nameof(connectorId))
            : Names[source];

    /// <summary>The answer source <paramref name="name"/> stands for; false for <see cref="Auto"/> and unknown names.</summary>
    public static bool TryParse(string name, out AnswerSource source)
    {
        foreach (var (candidate, candidateName) in Names)
        {
            if (string.Equals(candidateName, name, StringComparison.Ordinal))
            {
                source = candidate;
                return true;
            }
        }

        source = default;
        return false;
    }

    public static string Of(AnswerSourceChosenBy chosenBy) => chosenBy switch
    {
        AnswerSourceChosenBy.Picker => "picker",
        AnswerSourceChosenBy.Request => "request",
        AnswerSourceChosenBy.Fallback => "fallback",
        _ => throw new ArgumentOutOfRangeException(nameof(chosenBy), chosenBy, "Unknown way of choosing."),
    };
}
