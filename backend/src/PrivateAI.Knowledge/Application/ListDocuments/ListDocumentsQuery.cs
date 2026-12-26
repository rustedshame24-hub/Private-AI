using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.ListDocuments;

/// <summary>Which documents are in the knowledge base, with their status? Newest upload first.</summary>
/// <param name="Limit">Most documents to return; <c>null</c> for <see cref="ListLimit.Default"/>.</param>
public sealed record ListDocumentsQuery(int? Limit) : IQuery<Validated<IReadOnlyList<KnowledgeDocumentSummary>>>;
