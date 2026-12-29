using Mediator;

namespace PrivateAI.Knowledge.Application.ListUnfinishedDocuments;

/// <summary>
/// Which documents did an earlier run leave processing or half deleted? Oldest upload first. The background worker queues
/// them again after a restart, so an interrupted document is not stuck forever.
/// </summary>
public sealed record ListUnfinishedDocumentsQuery : IQuery<IReadOnlyList<UnfinishedDocument>>;
