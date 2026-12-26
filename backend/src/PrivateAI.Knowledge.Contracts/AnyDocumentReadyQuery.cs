using Mediator;

namespace PrivateAI.Knowledge.Contracts;

/// <summary>Can the documents answer a question, that is, is at least one of them ready to search?</summary>
public sealed record AnyDocumentReadyQuery : IQuery<bool>;
