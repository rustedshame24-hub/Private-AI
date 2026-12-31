using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.CreateTestQuestion;

public sealed class CreateTestQuestionValidator : IInputValidator<CreateTestQuestionCommand>
{
    public InvalidInput? Validate(CreateTestQuestionCommand message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (string.IsNullOrWhiteSpace(message.Question))
        {
            return new InvalidInput("question", "Question must not be empty.");
        }

        if (!SourceId.IsValid(message.Source))
        {
            return new InvalidInput("source", "Source must be the id of an answer source.");
        }

        if (message.MustBeNotFound && message.MustSay?.Any(words => !string.IsNullOrWhiteSpace(words)) == true)
        {
            return new InvalidInput("mustSay", "Leave this empty when the answer must be that nothing was found.");
        }

        return TooLong("question", message.Question)
            ?? TooLong("before", message.Before)
            ?? Phrases("mustSay", message.MustSay)
            ?? Phrases("mustNotSay", message.MustNotSay);
    }

    private static InvalidInput? TooLong(string field, string? text) =>
        text?.Length > TestQuestion.MaxQuestionLength
            ? new InvalidInput(field, $"A question must be at most {TestQuestion.MaxQuestionLength} characters.")
            : null;

    private static InvalidInput? Phrases(string field, IReadOnlyList<string?>? phrases)
    {
        var written = (phrases ?? []).Where(phrase => !string.IsNullOrWhiteSpace(phrase)).ToList();
        if (written.Count > TestQuestion.MaxPhrases)
        {
            return new InvalidInput(field, $"There can be at most {TestQuestion.MaxPhrases}.");
        }

        if (written.Any(phrase => phrase!.Length > TestQuestion.MaxPhraseLength))
        {
            return new InvalidInput(field, $"Each must be at most {TestQuestion.MaxPhraseLength} characters.");
        }

        // "/" alone would never be found, and nobody would know why.
        return written.Any(phrase => !phrase!.Any(char.IsLetterOrDigit))
            ? new InvalidInput(field, "Each must have a letter or a digit.")
            : null;
    }
}
