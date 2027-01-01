using Mediator;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application.ReadConversations;

/// <summary>Reads conversations back for another module, without what a system or a document answered.</summary>
public sealed class ReadConversationsHandler(IConversationReadOnlyRepository repository, AnswerSources sources)
    : IQueryHandler<ReadConversationsQuery, IReadOnlyList<ConversationRead>>
{
    public async ValueTask<IReadOnlyList<ConversationRead>> Handle(ReadConversationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var read = new List<ConversationRead>();
        foreach (var id in query.ConversationIds)
        {
            if (await repository.GetAsync(id, cancellationToken) is { } conversation)
            {
                read.Add(Read(conversation));
            }
        }

        return read;
    }

    private ConversationRead Read(Conversation conversation)
    {
        var data = DataSaid.In(conversation);
        var exchanges = new List<ExchangeRead>();
        foreach (var exchange in Exchange.Of(conversation.Messages).Where(exchange => !exchange.LooksBack))
        {
            var source = exchange.AnsweredFrom(sources);
            if (source is not null)
            {
                data.Add(exchange.Reply!.Content);
            }

            if (!exchange.SaysNothing)
            {
                var answer = source is null && exchange.Reply is { } reply ? data.Without(reply.Content) : "";
                exchanges.Add(new ExchangeRead(
                    exchange.Question.Sequence, exchange.Question.CreatedAt, exchange.Question.Question, answer.Length > 0 ? answer : null, source));
            }
        }

        return new ConversationRead(conversation.Id, conversation.Title, conversation.Summary?.FactLines ?? [], exchanges);
    }
}
