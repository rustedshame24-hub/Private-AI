namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// The ids of the answer sources that come with the application, for the few places that mean one of them in
/// particular. Nothing goes through this list: a source is known by registering it (<see cref="IAnswerSource"/>).
/// </summary>
public static class BuiltInSources
{
    /// <summary>The model alone, with the conversation's history: greetings, writing help, general knowledge.</summary>
    public static SourceId Chat { get; } = new("chat");

    /// <summary>Passages from the uploaded company documents, cited as [n].</summary>
    public static SourceId Documents { get; } = new("documents");

    /// <summary>Attendance from the HR system, through the attendance tools.</summary>
    public static SourceId Attendance { get; } = new("attendance");

    /// <summary>Employee data from the HR system, through the employee tools.</summary>
    public static SourceId Employees { get; } = new("employees");
}
