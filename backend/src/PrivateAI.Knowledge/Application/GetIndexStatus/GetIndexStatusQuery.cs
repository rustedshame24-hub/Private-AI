using Mediator;

namespace PrivateAI.Knowledge.Application.GetIndexStatus;

/// <summary>Can the documents be searched now, and is the index being built again?</summary>
public sealed record GetIndexStatusQuery : IQuery<IndexStatus>;
