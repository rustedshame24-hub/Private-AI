using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.ListTestQuestions;

/// <summary>Use case "someone looks at the test questions".</summary>
public sealed class ListTestQuestionsHandler(ITestQuestionReadOnlyRepository questions)
    : IQueryHandler<ListTestQuestionsQuery, Validated<IReadOnlyList<TestQuestionDetails>>>
{
    public async ValueTask<Validated<IReadOnlyList<TestQuestionDetails>>> Handle(ListTestQuestionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return Validated.Accept(await questions.ListAsync(query.Limit ?? ListLimit.Default, cancellationToken));
    }
}
