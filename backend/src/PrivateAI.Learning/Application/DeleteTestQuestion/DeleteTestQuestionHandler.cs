using Mediator;

namespace PrivateAI.Learning.Application.DeleteTestQuestion;

/// <summary>Use case "someone deletes a test question", for good.</summary>
public sealed class DeleteTestQuestionHandler(ITestQuestionRepository questions) : ICommandHandler<DeleteTestQuestionCommand, bool>
{
    public async ValueTask<bool> Handle(DeleteTestQuestionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await questions.DeleteAsync(command.Id, cancellationToken);
    }
}
