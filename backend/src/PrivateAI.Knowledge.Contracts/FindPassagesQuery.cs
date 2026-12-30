using Mediator;

namespace PrivateAI.Knowledge.Contracts;

/// <summary>
/// Which passages of the ready documents answer a chat message? Those that mention a code in it first, then the most
/// similar; empty when none is similar enough or no document mentions a code clearly asked for. Unlike
/// a search the user types, a message that is too long is cut, not refused.
/// </summary>
/// <param name="Message">What the user wrote; not blank.</param>
/// <exception cref="EmbeddingModelException">The message could not be turned into a search vector.</exception>
/// <exception cref="KnowledgeIndexException">The document index could not be searched.</exception>
public sealed record FindPassagesQuery(string Message) : IQuery<IReadOnlyList<KnowledgeSearchResult>>;
