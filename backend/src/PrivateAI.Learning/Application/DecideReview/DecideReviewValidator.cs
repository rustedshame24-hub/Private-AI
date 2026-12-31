using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.DecideReview;

public sealed class DecideReviewValidator : IInputValidator<DecideReviewCommand>
{
    public InvalidInput? Validate(DecideReviewCommand message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return EnumCode.TryRead<ReviewDecision>(message.Decision, out _)
            ? null
            : new InvalidInput("decision", $"Decision must be one of: {string.Join(", ", EnumCode.All<ReviewDecision>())}.");
    }
}
