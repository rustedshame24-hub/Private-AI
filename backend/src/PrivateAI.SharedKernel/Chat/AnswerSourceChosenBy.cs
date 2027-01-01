namespace PrivateAI.SharedKernel.Chat;

/// <summary>How the answer source of a question was decided.</summary>
public enum AnswerSourceChosenBy
{
    /// <summary>The model chose it in the picker round.</summary>
    Picker = 0,

    /// <summary>The request named it, so no picker round ran.</summary>
    Request = 1,

    /// <summary>The picker's reply was unusable: the previous answer source, or plain chat.</summary>
    Fallback = 2,

    /// <summary>
    /// The words of the message said so, and no picker round ran: it goes on from the previous answer, refers to an earlier
    /// conversation, or has something to remember (<see cref="IAnswerSource.IsMeantBy"/>).
    /// </summary>
    Conversation = 3,
}
