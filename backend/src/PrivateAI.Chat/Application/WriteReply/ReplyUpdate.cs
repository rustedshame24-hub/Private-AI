using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>Progress of a reply as the user should see it.</summary>
public abstract record ReplyUpdate;

/// <summary>The answer source is known; always the first update, so the user can see where the answer will come from.</summary>
/// <param name="DocumentSearchFailure">
/// Why the documents could not be searched before the picker, which then chose without the closest passage; for the
/// caller to log. <c>null</c> when the search ran, or did not have to.
/// </param>
/// <param name="Label">The name to show for a connector; <c>null</c> for the built-in sources.</param>
public sealed record ReplySourceChosen(
    SourceId Source,
    AnswerSourceChosenBy ChosenBy,
    Exception? DocumentSearchFailure = null,
    string? Label = null) : ReplyUpdate;

/// <summary>
/// The document passages the reply may cite as [1], [2], in that order; empty when nothing relevant was found.
/// Only when the answer comes from the documents, before any text.
/// </summary>
public sealed record ReplySourcesFound(IReadOnlyList<MessageSource> Sources) : ReplyUpdate;

/// <summary>The next piece of the reply text.</summary>
public sealed record ReplyText(string Text) : ReplyUpdate;

/// <summary>A tool was run for the reply (for example the HR system was asked); the answer follows.</summary>
public sealed record ReplyToolCalled(MessageToolCall ToolCall) : ReplyUpdate;

/// <summary>The reply is complete and saved; always the last update.</summary>
/// <param name="Label">The name to show for the connector the answer came from; <c>null</c> for the built-in sources.</param>
public sealed record ReplyFinished(Message AssistantMessage, string? Label = null) : ReplyUpdate;
