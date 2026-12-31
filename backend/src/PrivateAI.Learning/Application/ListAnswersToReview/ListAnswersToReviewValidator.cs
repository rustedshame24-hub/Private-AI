using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.ListAnswersToReview;

/// <summary>A reason there is, and the limit every list shares.</summary>
public sealed class ListAnswersToReviewValidator : IInputValidator<ListAnswersToReviewQuery>
{
    public InvalidInput? Validate(ListAnswersToReviewQuery message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return message.Reason is not null && !EnumCode.TryRead<ReviewReason>(message.Reason, out _)
            ? new InvalidInput("reason", $"Reason must be one of: {string.Join(", ", EnumCode.All<ReviewReason>())}.")
            : ListLimit.Validate(message.Limit);
    }
}
