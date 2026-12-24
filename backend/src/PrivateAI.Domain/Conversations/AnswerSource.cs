namespace PrivateAI.Domain.Conversations;

/// <summary>Where the answer to a question comes from.</summary>
public enum AnswerSource
{
    /// <summary>The model alone, with the conversation's history: greetings, writing help, general knowledge.</summary>
    Chat = 0,

    /// <summary>Passages from the uploaded company documents, cited as [n].</summary>
    Documents = 1,

    /// <summary>Attendance from the HR system, through the attendance tools.</summary>
    Attendance = 2,

    /// <summary>Employee data from the HR system, through the employee tools.</summary>
    Employees = 3,

    /// <summary>
    /// A system registered by a connector file, through that system's own tools. The reply says which system
    /// (<see cref="Message.AnswerConnector"/>): systems are configured, not known to the code.
    /// </summary>
    Connector = 4,
}
