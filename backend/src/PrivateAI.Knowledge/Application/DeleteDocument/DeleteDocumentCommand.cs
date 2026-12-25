using Mediator;

namespace PrivateAI.Knowledge.Application.DeleteDocument;

/// <summary>The user deletes a document. Answers <c>false</c> when there was no such document.</summary>
public sealed record DeleteDocumentCommand(Guid DocumentId) : ICommand<bool>;
