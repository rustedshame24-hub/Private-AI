using PrivateAI.API.Description;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.API.Chat;

// JSON shapes of the chat endpoints. Kept separate from domain classes so the API can stay
// stable while the inside changes.

/// <summary>Body of POST /api/chat.</summary>
/// <param name="ConversationId">Conversation to continue; omit to start a new one.</param>
/// <param name="Message">What the user typed.</param>
/// <param name="Model">Model to answer with; omit for the default (see GET /api/models).</param>
/// <param name="UseKnowledge">Older way to choose the documents: the same as source "documents"; default false.</param>
/// <param name="Source">
/// Where the answer comes from: "auto" (the default) lets the model choose; "chat", "documents" or the id of a
/// system registered by a connector file choose it. "useKnowledge" next to another source is refused.
/// </param>
internal sealed record SendMessageRequest(
    Guid? ConversationId = null,
    string? Message = null,
    string? Model = null,
    bool? UseKnowledge = null,
    string? Source = null);

/// <summary>First event of every reply stream ("conversation").</summary>
internal sealed record ConversationStartedEvent(Guid ConversationId, string Title, Guid UserMessageId, string Model);

/// <summary>Where the answer comes from ("source"), right after "conversation".</summary>
/// <param name="Source">chat, documents, or the id of a system registered by a connector file.</param>
/// <param name="ChosenBy">picker (the model chose), request (the request named it) fallback (the model's choice was unusable) or conversation (the words of the message say it).</param>
/// <param name="Label">The name to show for a connector, such as "Gudang"; null for the built-in sources, which the UI names itself.</param>
internal sealed record AnswerSourceEvent(string Source, [WordsOf<AnswerSourceChosenBy>] string ChosenBy, string? Label);

/// <summary>
/// Passages the reply may cite ("sources"), sent right after "source" when the answer comes from the documents.
/// An empty list means nothing relevant was found.
/// </summary>
internal sealed record SourcesEvent(IReadOnlyList<MessageSourceResponse> Sources);

/// <summary>
/// Earlier conversations the reply may cite ("conversations"), sent right after "source" when the answer comes from those. An empty
/// list means none was found.
/// </summary>
internal sealed record ConversationsEvent(IReadOnlyList<EarlierConversationResponse> Conversations);

/// <summary>
/// What the reply has to do with the notes of the user ("notes"), before any text. Only sent when it has: most replies have no such event.
/// </summary>
/// <param name="Read">Ids of the notes the model reads for it; GET /api/memories has what they say. Empty when the reply is about a note itself.</param>
/// <param name="Saved">The note the message asked for: delete it when the user takes it back.</param>
/// <param name="MayReplace">An earlier note about nearly the same: delete it when the user says it is replaced.</param>
/// <param name="Listed">The notes the user asked to see, latest first; null when they did not.</param>
internal sealed record NotesEvent(IReadOnlyList<Guid> Read, Guid? Saved, Guid? MayReplace, IReadOnlyList<Guid>? Listed)
{
    public static NotesEvent? From(NotesOfReply? notes) => notes is null ? null : new(notes.Read, notes.Saved, notes.MayReplace, notes.Listed);
}

/// <summary>One piece of reply text ("delta").</summary>
internal sealed record TextDeltaEvent(string Text);

/// <summary>
/// Reply failed after streaming had started ("error"). Code is Unavailable, ModelNotFound, Failed, Conflict,
/// EmbeddingUnavailable, EmbeddingModelNotFound, EmbeddingFailed, KnowledgeIndexUnavailable or MessageTooLong.
/// </summary>
internal sealed record ChatErrorEvent(string Code, string Message);

/// <summary>Body of GET /api/models.</summary>
internal sealed record ModelsResponse(string DefaultModel, IReadOnlyList<string> AllowedModels);
