using Mediator;

namespace PrivateAI.Knowledge.Contracts;

/// <summary>
/// Which passages of the ready documents are closest to a chat message? Most similar first; empty when none is
/// similar enough. Unlike a search the user types, a message that is too long is cut, not refused.
/// </summary>
/// <param name="Message">What the user wrote; not blank.</param>
/// <exception cref="EmbeddingModelException">The message could not be turned into a search vector.</exception>
/// <exception cref="KnowledgeIndexException">The document index could not be searched.</exception>
public sealed record FindPassagesQuery(string Message) : IQuery<IReadOnlyList<KnowledgeSearchResult>>;
