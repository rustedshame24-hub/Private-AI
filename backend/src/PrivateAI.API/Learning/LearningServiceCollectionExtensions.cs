using PrivateAI.Learning.Application.CreateTestQuestion;
using PrivateAI.Learning.Application.DecideReview;
using PrivateAI.Learning.Application.ListAnswersToReview;
using PrivateAI.Learning.Application.ListTestQuestions;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Learning;

internal static class LearningServiceCollectionExtensions
{
    /// <summary>Registers the input rules of the use cases for reviews and test questions. Their handlers are registered with the mediator, their ports with the database.</summary>
    public static IServiceCollection AddLearningUseCases(this IServiceCollection services) =>
        services
            .AddSingleton<IInputValidator<ListAnswersToReviewQuery>, ListAnswersToReviewValidator>()
            .AddSingleton<IInputValidator<DecideReviewCommand>, DecideReviewValidator>()
            .AddSingleton<IInputValidator<CreateTestQuestionCommand>, CreateTestQuestionValidator>()
            .AddSingleton<IInputValidator<ListTestQuestionsQuery>, ListTestQuestionsValidator>();
}
