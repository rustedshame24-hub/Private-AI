using System.Runtime.CompilerServices;
using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Learning.Application.RunEvaluation;

/// <summary>Use case "are the answers better now?". One that is stopped halfway saves nothing: half a score compares with none.</summary>
public sealed class RunEvaluationHandler(
    ISender sender,
    ITestQuestionRepository questions,
    IEvaluationRunRepository runs,
    ILearningUnitOfWork unitOfWork,
    ICurrentUser user,
    TimeProvider clock) : IStreamCommandHandler<RunEvaluationCommand, EvaluationUpdate>
{
    public async IAsyncEnumerable<EvaluationUpdate> Handle(
        RunEvaluationCommand command, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var setup = await sender.Send(new AnswerSetupQuery(), cancellationToken);
        var run = EvaluationRun.Start(setup, command.Rounds, user, clock.GetUtcNow());
        var asked = await questions.ListAllAsync(cancellationToken);
        yield return new EvaluationStarted(setup, asked.Count, command.Rounds);
        if (asked.Count == 0)
        {
            yield break;
        }

        for (var round = 1; round <= command.Rounds; round++)
        {
            foreach (var question in asked)
            {
                var begun = clock.GetTimestamp();
                var answer = await sender.Send(new AskQuestionQuery(question.Question, question.Before), cancellationToken);
                yield return new AnswerJudged(question, run.Judge(question, round, answer, clock.GetElapsedTime(begun)));
            }
        }

        if (run.HasAnswers)
        {
            var left = await questions.ListAllAsync(cancellationToken);
            run.End([.. left.Select(question => question.Id)], clock.GetUtcNow());
            runs.Add(run); // not before: answering saves on the same unit of work
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        yield return new EvaluationEnded(
            run.HasAnswers ? run.Number : null, run.Results.Count(result => result.IsRight), run.Results.Count);
    }
}
