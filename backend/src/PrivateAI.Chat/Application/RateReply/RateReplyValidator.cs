using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.RateReply;

/// <summary>Words the API knows, and a reason and a correction only for a wrong reply.</summary>
public sealed class RateReplyValidator : IInputValidator<RateReplyCommand>
{
    public InvalidInput? Validate(RateReplyCommand message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!EnumCode.TryRead<RatingVerdict>(message.Verdict, out var verdict))
        {
            return new InvalidInput("verdict", $"Verdict must be one of: {string.Join(", ", EnumCode.All<RatingVerdict>())}.");
        }

        if (message.Reason is not null && (verdict != RatingVerdict.Wrong || !EnumCode.TryRead<RatingReason>(message.Reason, out _)))
        {
            return new InvalidInput("reason", $"Only a wrong reply has a reason, which must be one of: {string.Join(", ", EnumCode.All<RatingReason>())}.");
        }

        if (string.IsNullOrWhiteSpace(message.Correction))
        {
            return null;
        }

        return verdict == RatingVerdict.Wrong && message.Correction.Length <= MessageRating.MaxCorrectionLength
            ? null
            : new InvalidInput("correction", $"Only a wrong reply has a correction, of at most {MessageRating.MaxCorrectionLength} characters.");
    }
}
