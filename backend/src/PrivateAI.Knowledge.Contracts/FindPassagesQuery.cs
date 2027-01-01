using Mediator;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Knowledge.Contracts;

/// <summary>
/// Which passages of the ready documents answer a chat message? Unlike a search the user types, a message that is too long is
/// cut, not refused.
/// </summary>
/// <param name="Message">What the user wrote; not blank.</param>
/// <param name="GoesOnFrom">The question it goes on from, searched together with it; <c>null</c> when it is one of its own.</param>
/// <exception cref="EmbeddingModelException">The message could not be turned into a search vector.</exception>
/// <exception cref="SearchIndexException">The document index could not be searched.</exception>
public sealed record FindPassagesQuery(string Message, string? GoesOnFrom = null) : IQuery<PassagesFound>;

/// <param name="Question">The whole question: the message, not cut, after the one it goes on from.</param>
/// <param name="Passages">
/// Those that mention a code in the question first, then the most similar, then those that share rare words with it; empty when
/// none is similar enough or no document mentions a code clearly asked for.
/// </param>
public sealed record PassagesFound(string Question, IReadOnlyList<KnowledgeSearchResult> Passages)
{
    /// <summary>The codes clearly asked for that no document mentions, such as "M-15"; empty when that is not why nothing was found.</summary>
    public IReadOnlyList<string> MissingCodes { get; init; } = [];
}
