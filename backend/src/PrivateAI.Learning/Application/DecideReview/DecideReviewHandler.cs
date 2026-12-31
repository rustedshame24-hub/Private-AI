using Mediator;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.DecideReview;

/// <summary>Use case "someone decides what to do with an answer". Deciding again replaces the decision.</summary>
public sealed class DecideReviewHandler(
    IReviewReadOnlyRepository answers,
    IAnswerReviewRepository reviews,
    ILearningUnitOfWork unitOfWork,
    ICurrentUser reviewer,
    TimeProvider clock) : ICommandHandler<DecideReviewCommand, Validated<bool>>
{
    public async ValueTask<Validated<bool>> Handle(DecideReviewCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Also what keeps a user from deciding about a question they may not see.
        if (await answers.GetAsync(command.QuestionId, cancellationToken) is null)
        {
            return Validated.Accept(false);
        }

        _ = EnumCode.TryRead<ReviewDecision>(command.Decision, out var decision); // the validator has read it already
        var now = clock.GetUtcNow();
        if (await reviews.GetAsync(command.QuestionId, cancellationToken) is { } review)
        {
            review.DecideAgain(decision, reviewer, now);
        }
        else
        {
            reviews.Add(AnswerReview.Of(command.QuestionId, decision, reviewer, now));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Validated.Accept(true);
    }
}
