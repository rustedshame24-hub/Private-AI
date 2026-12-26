using Mediator;

namespace PrivateAI.Knowledge.Application.ProcessDocument;

/// <summary>Make an uploaded document searchable. Sent by the background worker, one document at a time.</summary>
public sealed record ProcessDocumentCommand(Guid DocumentId) : ICommand<ProcessDocumentOutcome>;
