using Mediator;

namespace PrivateAI.Learning.Application.GetAnswerToReview;

/// <summary>Use case "someone looks at how a question was answered".</summary>
public sealed class GetAnswerToReviewHandler(IReviewReadOnlyRepository answers) : IQueryHandler<GetAnswerToReviewQuery, AnswerWithTrace?>
{
    public async ValueTask<AnswerWithTrace?> Handle(GetAnswerToReviewQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return await answers.GetAsync(query.QuestionId, cancellationToken);
    }
}
