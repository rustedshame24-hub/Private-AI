namespace PrivateAI.API.Contracts;

// JSON shapes of the chat endpoints. Kept separate from domain classes so the API can stay
// stable while the inside changes.

/// <summary>Body of POST /api/chat.</summary>
/// <param name="ConversationId">Conversation to continue; omit to start a new one.</param>
/// <param name="Message">What the user typed.</param>
/// <param name="Model">Model to answer with; omit for the default (see GET /api/models).</param>
/// <param name="UseKnowledge">Answer from the uploaded documents, citing them as [1], [2]; default false.</param>
/// <param name="UseAttendance">Let the model look up attendance in the HR system; default false.</param>
/// <param name="UseEmployees">Let the model look up the employees in the HR system; default false. At most one of the three.</param>
internal sealed record SendMessageRequest(
    Guid? ConversationId, string? Message, string? Model, bool? UseKnowledge = null, bool? UseAttendance = null, bool? UseEmployees = null);

/// <summary>First event of every reply stream ("conversation").</summary>
internal sealed record ConversationStartedEvent(Guid ConversationId, string Title, Guid UserMessageId, string Model);

/// <summary>
/// Passages the reply may cite ("sources"), sent right after "conversation" when the documents were searched.
/// An empty list means nothing relevant was found.
/// </summary>
internal sealed record SourcesEvent(IReadOnlyList<MessageSourceResponse> Sources);

/// <summary>One piece of reply text ("delta").</summary>
internal sealed record TextDeltaEvent(string Text);

/// <summary>Reply failed after streaming had started ("error"). Code is Unavailable, ModelNotFound, Failed or Conflict.</summary>
internal sealed record ChatErrorEvent(string Code, string Message);

/// <summary>Body of GET /api/models.</summary>
internal sealed record ModelsResponse(string DefaultModel, IReadOnlyList<string> AllowedModels);
