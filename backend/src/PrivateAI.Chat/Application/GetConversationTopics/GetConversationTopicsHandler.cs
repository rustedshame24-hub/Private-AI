using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application.GetConversationTopics;

/// <summary>Tells another module what a conversation is about, for finding it again.</summary>
public sealed class GetConversationTopicsHandler(IConversationReadOnlyRepository repository, AnswerSources sources)
    : IQueryHandler<ConversationTopicsQuery, ConversationTopics?>
{
    /// <summary>A pasted text is about what its beginning says, and an embedding model reads only so much.</summary>
    private const int MaxQuestionCharacters = 400;

    public async ValueTask<ConversationTopics?> Handle(ConversationTopicsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return await repository.GetAsync(query.ConversationId, cancellationToken) is { } conversation
            ? new ConversationTopics(
                conversation.Id,
                SavedConversationVersion.Of(conversation).Version,
                conversation.Summary?.FactLines ?? [],
                [
                    .. Exchange.Of(conversation.Messages)
                        .Where(exchange => !exchange.SaysNothing && !exchange.LooksBack)
                        .Select(Topic)
                        .GroupBy(topic => topic.Text, StringComparer.OrdinalIgnoreCase)
                        .Select(same => same.Last())
                        .OrderBy(topic => topic.Sequence),
                ])
            : null;
    }

    private QuestionTopic Topic(Exchange exchange)
    {
        var text = string.Join(' ', exchange.Question.Question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        text = text.Length > MaxQuestionCharacters ? $"{text[..MaxQuestionCharacters]}…" : text;
        return new QuestionTopic(
            exchange.Question.Sequence, exchange.AnsweredFrom(sources) is { Length: > 0 } source ? $"{source}: {text}" : text);
    }
}
