using Mediator;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.CreateTestQuestion;

/// <summary>Use case "someone makes a test question of an answer that went wrong". The question and the decision are saved together.</summary>
public sealed class CreateTestQuestionHandler(
    IReviewReadOnlyRepository answers,
    IAnswerReviewRepository reviews,
    ITestQuestionRepository questions,
    ILearningUnitOfWork unitOfWork,
    ICurrentUser author,
    TimeProvider clock) : ICommandHandler<CreateTestQuestionCommand, Validated<Guid?>>
{
    public async ValueTask<Validated<Guid?>> Handle(CreateTestQuestionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Also what keeps a user from deciding about a question they may not see.
        if (await answers.GetAsync(command.ReviewedQuestionId, cancellationToken) is null)
        {
            return Validated.Accept<Guid?>(null);
        }

        var now = clock.GetUtcNow();
        var question = TestQuestion.Create(
            command.Question!,
            command.Before,
            new SourceId(command.Source!),
            new ExpectedWords(command.MustBeNotFound, Written(command.MustSay), Written(command.MustNotSay)),
            author,
            now);
        questions.Add(question);
        await reviews.DecideAsync(command.ReviewedQuestionId, ReviewDecision.BecameTest, author, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Validated.Accept<Guid?>(question.Id);
    }

    private static List<string> Written(IReadOnlyList<string?>? phrases) => [.. (phrases ?? []).OfType<string>()];
}
