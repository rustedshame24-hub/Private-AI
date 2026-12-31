using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.Learning.Domain;

namespace PrivateAI.Learning.Application.RunEvaluation;

/// <summary>Ask every test question, judge the answers, and save the score. It takes minutes, so each answer is reported as it comes.</summary>
/// <param name="Rounds">How often to ask all of them, 1 to <see cref="EvaluationRun.MaxRounds"/>: a model does not always answer the same.</param>
public sealed record RunEvaluationCommand(int Rounds) : IStreamCommand<EvaluationUpdate>;

/// <summary>Progress of a run.</summary>
public abstract record EvaluationUpdate;

/// <summary>Always the first. With no questions it is also the last.</summary>
public sealed record EvaluationStarted(AnswerSetup Setup, int Questions, int Rounds) : EvaluationUpdate;

/// <summary>One question was answered.</summary>
public sealed record AnswerJudged(TestQuestion Question, EvaluationResult Result) : EvaluationUpdate;

/// <summary>Always the last when there are questions.</summary>
/// <param name="Number">The saved run; <c>null</c> when nothing was answered, so that there is nothing worth saving.</param>
public sealed record EvaluationEnded(int? Number, int Right, int Asked) : EvaluationUpdate;
