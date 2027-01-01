using Mediator;
using PrivateAI.Chat.Contracts;

namespace PrivateAI.Chat.Application.GetConversationTitles;

/// <summary>Tells another module what conversations it has the ids of are called.</summary>
public sealed class GetConversationTitlesHandler(IConversationReadOnlyRepository repository)
    : IQueryHandler<ConversationTitlesQuery, IReadOnlyDictionary<Guid, string>>
{
    public async ValueTask<IReadOnlyDictionary<Guid, string>> Handle(ConversationTitlesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return query.ConversationIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await repository.GetTitlesAsync(query.ConversationIds, cancellationToken);
    }
}
