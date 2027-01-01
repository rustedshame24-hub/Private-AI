using Mediator;
using PrivateAI.Chat.Contracts;

namespace PrivateAI.Chat.Application.FindSaidToModel;

/// <summary>Tells another module what the user said last, when only the model answered it.</summary>
public sealed class FindSaidToModelHandler(IConversationReadOnlyRepository repository, AnswerSources sources) : IQueryHandler<SaidToModelQuery, SaidToModel?>
{
    public async ValueTask<SaidToModel?> Handle(SaidToModelQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return await repository.GetAsync(query.ConversationId, cancellationToken) is { } conversation
            && Exchange.Of(conversation.Messages).Last() is { Reply: { CanBeRated: true, Model: { } model } reply } last
            && reply.Id == query.ReplyId
            && last.AnsweredFrom(sources) is null
            ? new SaidToModel(last.Question.Content, model)
            : null;
    }
}
