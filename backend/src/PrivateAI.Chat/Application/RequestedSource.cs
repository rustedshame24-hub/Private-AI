using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>An answer source a request names; <paramref name="ConnectorId"/> for a connector.</summary>
internal sealed record RequestedSource(AnswerSource Source, string? ConnectorId = null)
{
    /// <summary>
    /// The source a checked message names, by <see cref="SendChatMessageCommand.Source"/> (a built-in name or a
    /// connector's id) or by an older flag; <c>null</c> to let the model choose.
    /// </summary>
    public static RequestedSource? Of(SendChatMessageCommand message) =>
        message.Source is null ? ByFlag(message) : ByName(message.Source);

    /// <summary>The source an older flag names; <c>null</c> when none is set.</summary>
    public static RequestedSource? ByFlag(SendChatMessageCommand message) =>
        message.UseKnowledge ? new(AnswerSource.Documents)
        : message.UseAttendance ? new(AnswerSource.Attendance)
        : message.UseEmployees ? new(AnswerSource.Employees)
        : null;

    /// <summary>The source with this name; <c>null</c> for "auto". A name that is not built in is a connector's id.</summary>
    public static RequestedSource? ByName(string name) =>
        name == AnswerSourceNames.Auto ? null
        : AnswerSourceNames.TryParse(name, out var source) ? new(source)
        : new(AnswerSource.Connector, name);
}
