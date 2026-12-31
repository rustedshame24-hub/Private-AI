using PrivateAI.Learning.Application.DecideReview;
using PrivateAI.Learning.Application.ListAnswersToReview;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Learning;

internal static class LearningServiceCollectionExtensions
{
    /// <summary>Registers the input rules of the review use cases. Their handlers are registered with the mediator, their ports with the database.</summary>
    public static IServiceCollection AddLearningUseCases(this IServiceCollection services) =>
        services
            .AddSingleton<IInputValidator<ListAnswersToReviewQuery>, ListAnswersToReviewValidator>()
            .AddSingleton<IInputValidator<DecideReviewCommand>, DecideReviewValidator>();
}
