using Mediator;

namespace PrivateAI.Knowledge.Application.CleanUpDocument;

/// <summary>
/// Finish what deleting a document started. Sent by the background worker; answers <c>false</c> when there was nothing left
/// to do. Safe to send again after a failure.
/// </summary>
public sealed record CleanUpDocumentCommand(Guid DocumentId) : ICommand<bool>;
