using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.ListTestQuestions;

public sealed class ListTestQuestionsValidator : IInputValidator<ListTestQuestionsQuery>
{
    public InvalidInput? Validate(ListTestQuestionsQuery message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return ListLimit.Validate(message.Limit);
    }
}
