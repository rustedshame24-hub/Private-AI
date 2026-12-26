using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>The answer source a request names, in one of the two ways it can.</summary>
internal static class RequestedSource
{
    /// <summary>
    /// The source a checked message names, by <see cref="SendChatMessageCommand.Source"/> or by an older flag;
    /// <c>null</c> to let the model choose.
    /// </summary>
    public static SourceId? Of(SendChatMessageCommand message) =>
        message.Source is null ? ByFlag(message)
        : message.Source == AnswerSourceNames.Auto ? null
        : new SourceId(message.Source);

    /// <summary>The source an older flag names; <c>null</c> when none is set.</summary>
    public static SourceId? ByFlag(SendChatMessageCommand message) =>
        message.UseKnowledge ? AnswerSourceNames.Documents
        : message.UseAttendance ? AnswerSourceNames.Attendance
        : message.UseEmployees ? AnswerSourceNames.Employees
        : null;
}
