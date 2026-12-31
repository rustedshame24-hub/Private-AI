using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.DecideReview;

public sealed class DecideReviewValidator : IInputValidator<DecideReviewCommand>
{
    /// <summary>The third, <see cref="ReviewDecision.BecameTest"/>, comes with the question itself.</summary>
    private static readonly ReviewDecision[] Allowed = [ReviewDecision.Done, ReviewDecision.Ignored];

    public InvalidInput? Validate(DecideReviewCommand message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return EnumCode.TryRead<ReviewDecision>(message.Decision, out var decision) && Allowed.Contains(decision)
            ? null
            : new InvalidInput("decision", $"Decision must be one of: {string.Join(", ", Allowed.Select(EnumCode.Of))}.");
    }
}
