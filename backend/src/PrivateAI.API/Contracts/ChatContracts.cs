namespace PrivateAI.API.Contracts;

// JSON shapes of the chat endpoints. Kept separate from domain classes so the API can stay
// stable while the inside changes.

/// <summary>Body of POST /api/chat.</summary>
/// <param name="ConversationId">Conversation to continue; omit to start a new one.</param>
/// <param name="Message">What the user typed.</param>
/// <param name="Model">Model to answer with; omit for the default (see GET /api/models).</param>
/// <param name="UseKnowledge">Older way to choose the documents: the same as source "documents"; default false.</param>
/// <param name="UseAttendance">Older way to choose attendance: the same as source "attendance"; default false.</param>
/// <param name="UseEmployees">Older way to choose the employees: the same as source "employees"; default false. At most one of the three.</param>
/// <param name="Source">
/// Where the answer comes from: "auto" (the default) lets the model choose; "chat", "documents", "attendance" or
/// "employees" choose it. A flag naming another source is refused.
/// </param>
internal sealed record SendMessageRequest(
    Guid? ConversationId,
    string? Message,
    string? Model,
    bool? UseKnowledge = null,
    bool? UseAttendance = null,
    bool? UseEmployees = null,
    string? Source = null);

/// <summary>First event of every reply stream ("conversation").</summary>
internal sealed record ConversationStartedEvent(Guid ConversationId, string Title, Guid UserMessageId, string Model);

/// <summary>Where the answer comes from ("source"), right after "conversation".</summary>
/// <param name="Source">chat, documents, attendance, employees, or the id of a system registered by a connector file.</param>
/// <param name="ChosenBy">picker (the model chose), request (the request named it) or fallback (the model's choice was unusable).</param>
/// <param name="Label">The name to show for a connector, such as "Maintenance"; null for the built-in sources, which the UI names itself.</param>
internal sealed record AnswerSourceEvent(string Source, string ChosenBy, string? Label);

/// <summary>
/// Passages the reply may cite ("sources"), sent right after "source" when the answer comes from the documents.
/// An empty list means nothing relevant was found.
/// </summary>
internal sealed record SourcesEvent(IReadOnlyList<MessageSourceResponse> Sources);

/// <summary>One piece of reply text ("delta").</summary>
internal sealed record TextDeltaEvent(string Text);

/// <summary>
/// Reply failed after streaming had started ("error"). Code is Unavailable, ModelNotFound, Failed, Conflict,
/// EmbeddingUnavailable, EmbeddingModelNotFound, EmbeddingFailed, KnowledgeIndexUnavailable or MessageTooLong.
/// </summary>
internal sealed record ChatErrorEvent(string Code, string Message);

/// <summary>Body of GET /api/models.</summary>
internal sealed record ModelsResponse(string DefaultModel, IReadOnlyList<string> AllowedModels);
