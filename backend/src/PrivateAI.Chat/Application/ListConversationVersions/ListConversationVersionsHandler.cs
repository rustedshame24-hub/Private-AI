using Mediator;
using PrivateAI.Chat.Contracts;

namespace PrivateAI.Chat.Application.ListConversationVersions;

/// <summary>Tells another module which conversations there are, without reading any of them.</summary>
public sealed class ListConversationVersionsHandler(IConversationReadOnlyRepository repository)
    : IQueryHandler<ConversationVersionsQuery, IReadOnlyList<ConversationVersion>>
{
    public async ValueTask<IReadOnlyList<ConversationVersion>> Handle(ConversationVersionsQuery query, CancellationToken cancellationToken) =>
    [
        .. (await repository.ListVersionsAsync(cancellationToken))
            .Select(saved => new ConversationVersion(saved.ConversationId, saved.OwnerId, saved.TenantId, saved.Version)),
    ];
}
