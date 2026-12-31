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
        await reviews.DecideAsync(command.QuestionId, decision, reviewer, clock.GetUtcNow(), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Validated.Accept(true);
    }
}
