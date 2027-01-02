using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>Progress of a reply as the user should see it.</summary>
public abstract record ReplyUpdate;

/// <summary>The answer source is known; always the first update, so the user can see where the answer will come from.</summary>
/// <param name="Label">The name to show for it.</param>
/// <param name="HintFailure">
/// Why a source could not look at the question before the picker, which then chose without its hint; for the caller to
/// log. <c>null</c> when all could, or did not have to.
/// </param>
public sealed record ReplySourceChosen(
    SourceId Source,
    AnswerSourceChosenBy ChosenBy,
    string Label,
    Exception? HintFailure = null) : ReplyUpdate;

/// <summary>
/// The document passages the reply may cite as [1], [2], in that order; empty when nothing relevant was found.
/// Only when the answer comes from the documents, before any text.
/// </summary>
public sealed record ReplySourcesFound(IReadOnlyList<MessageSource> Sources) : ReplyUpdate;

/// <summary>
/// The earlier conversations the reply may cite as [1], [2], in that order; empty when none was found. Only when the answer comes
/// from those, before any text.
/// </summary>
public sealed record ReplyConversationsFound(IReadOnlyList<EarlierConversation> Conversations) : ReplyUpdate;

/// <summary>What the reply has to do with the notes of the user, before any text. Only when it has.</summary>
/// <param name="Failure">Why not every note could be looked at, for the caller to log; <c>null</c> when they all could.</param>
public sealed record ReplyNotesUsed(NotesOfReply Notes, Exception? Failure) : ReplyUpdate;

/// <summary>The next piece of the reply text.</summary>
public sealed record ReplyText(string Text) : ReplyUpdate;

/// <summary>A tool was run for the reply (for example the HR system was asked); the answer follows.</summary>
/// <param name="Shown">How the user is shown it.</param>
/// <param name="LeftOut">The arguments the model filled in although the question does not mention them, by name.</param>
public sealed record ReplyToolCalled(ShownToolCall Shown, IReadOnlyList<string> LeftOut) : ReplyUpdate
{
    /// <summary>The call, with the arguments it really ran with.</summary>
    public MessageToolCall ToolCall => Shown.ToolCall;
}

/// <summary>The reply is complete and saved; always the last update.</summary>
/// <param name="Label">The name to show for where the answer came from.</param>
/// <param name="ToolCalls">How the user is shown its tool calls; <c>null</c> when no tools were offered.</param>
public sealed record ReplyFinished(Message AssistantMessage, string Label, IReadOnlyList<ShownToolCall>? ToolCalls = null) : ReplyUpdate;
