namespace PrivateAI.SharedKernel.Chat;

/// <summary>The built-in answer sources by id, and the names the API uses around them.</summary>
public static class AnswerSourceNames
{
    /// <summary>Lets the model choose the answer source.</summary>
    public const string Auto = "auto";

    /// <summary>The model alone, with the conversation's history: greetings, writing help, general knowledge.</summary>
    public static SourceId Chat { get; } = new("chat");

    /// <summary>Passages from the uploaded company documents, cited as [n].</summary>
    public static SourceId Documents { get; } = new("documents");

    /// <summary>Attendance from the HR system, through the attendance tools.</summary>
    public static SourceId Attendance { get; } = new("attendance");

    /// <summary>Employee data from the HR system, through the employee tools.</summary>
    public static SourceId Employees { get; } = new("employees");

    /// <summary>
    /// The names the answer source picker's model replies with for the built-in sources. A connector's id must not be
    /// one of them, nor one of <see cref="All"/>.
    /// </summary>
    public static IReadOnlyDictionary<SourceId, string> PickerLabels { get; } = new Dictionary<SourceId, string>
    {
        [Chat] = "biasa",
        [Documents] = "dokumen",
        [Attendance] = "absensi",
        [Employees] = "karyawan",
    };

    /// <summary>Every name a request may use for a built-in source, <see cref="Auto"/> first.</summary>
    public static IReadOnlyList<string> All { get; } = [Auto, .. PickerLabels.Keys.Select(source => source.Value)];

    /// <summary>False for a connector's id.</summary>
    public static bool IsBuiltIn(SourceId source) => PickerLabels.ContainsKey(source);

    public static string Of(AnswerSourceChosenBy chosenBy) => chosenBy switch
    {
        AnswerSourceChosenBy.Picker => "picker",
        AnswerSourceChosenBy.Request => "request",
        AnswerSourceChosenBy.Fallback => "fallback",
        _ => throw new ArgumentOutOfRangeException(nameof(chosenBy), chosenBy, "Unknown way of choosing."),
    };
}
