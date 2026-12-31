using Mediator;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.ListAnswersToReview;

/// <summary>Use case "someone looks for answers that went wrong".</summary>
public sealed class ListAnswersToReviewHandler(IReviewReadOnlyRepository answers)
    : IQueryHandler<ListAnswersToReviewQuery, Validated<AnswersToReview>>
{
    public async ValueTask<Validated<AnswersToReview>> Handle(ListAnswersToReviewQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        ReviewReason? reason = EnumCode.TryRead<ReviewReason>(query.Reason, out var known) ? known : null;
        return Validated.Accept(new AnswersToReview(
            await answers.ListAsync(reason, query.Limit ?? ListLimit.Default, cancellationToken),
            await answers.TallyCheckMarksAsync(cancellationToken)));
    }
}
