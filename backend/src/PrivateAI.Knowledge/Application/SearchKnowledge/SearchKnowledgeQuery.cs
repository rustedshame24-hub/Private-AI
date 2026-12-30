using Mediator;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.SearchKnowledge;

/// <summary>
/// Which passages of the uploaded documents answer this question? Those that mention a code in it first, then the most
/// similar, then those that share rare words with it; empty when none is similar enough or no document mentions a code clearly
/// asked for. For the search the user types; another module sends <see cref="FindPassagesQuery"/>.
/// </summary>
/// <param name="Query">The question, as the user typed it.</param>
/// <param name="Limit">How many chunks to return at most; <c>null</c> for the configured default.</param>
public sealed record SearchKnowledgeQuery(string? Query, int? Limit) : IQuery<Validated<IReadOnlyList<KnowledgeSearchResult>>>;
