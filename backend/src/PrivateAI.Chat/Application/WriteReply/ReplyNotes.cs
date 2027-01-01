using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Diagnostics;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>What is written down while one reply is made, for its <see cref="AnswerTrace"/>.</summary>
internal sealed class ReplyNotes(string model, AnswerVersions versions, TimeProvider clock)
{
    private readonly DateTimeOffset _startedAt = clock.GetUtcNow();
    private readonly long _started = clock.GetTimestamp();
    private readonly List<AnswerStep> _steps = [];
    private readonly List<RefusedRewrite> _refusedRewrites = [];
    private readonly SortedSet<AnswerProblem> _problems = [];

    public MessageKind? Kind { get; set; }

    public SourceId? Source { get; private set; }

    public AnswerSourceChosenBy? ChosenBy { get; private set; }

    public string? HintFailure { get; private set; }

    public double? Temperature { get; set; }

    public int? SummarisedMessages { get; set; }

    /// <summary>Whether the trace was made. It is made once: with the reply, or when there will be none.</summary>
    public bool HasEnded { get; private set; }

    public void Chose(SourceId source, AnswerSourceChosenBy chosenBy, Exception? hintFailure) =>
        (Source, ChosenBy, HintFailure) = (source, chosenBy, hintFailure is null ? null : ReplyFailure.CodeOf(hintFailure));

    public void Found(AnswerProblem problem) => _problems.Add(problem);

    public void Refused(string rewrite, IEnumerable<RewriteProblem> problems) =>
        _refusedRewrites.Add(new RefusedRewrite(rewrite, [.. problems.Select(problem => problem.Kind).Distinct()]));

    /// <summary>The moment a step begins, for <see cref="Did"/>.</summary>
    public long Begin() => clock.GetTimestamp();

    /// <param name="cost">What the model reported; <c>null</c> for a step without it, or one that failed.</param>
    public void Did(AnswerStepKind step, long begun, GenerationStats? cost = null) =>
        _steps.Add(new AnswerStep(step, clock.GetElapsedTime(begun), cost?.PromptTokens ?? 0, cost?.CompletionTokens ?? 0));

    /// <summary>Does a step and notes how long it took, also when it fails.</summary>
    public async Task<T> DoAsync<T>(AnswerStepKind step, Func<Task<T>> work, Func<T, GenerationStats?>? cost = null)
    {
        var begun = Begin();
        GenerationStats? stats = null;
        try
        {
            var result = await work();
            stats = cost?.Invoke(result);
            return result;
        }
        finally
        {
            Did(step, begun, stats);
        }
    }

    public AnswerTrace End(AnswerOutcome outcome, string? failure = null)
    {
        HasEnded = true;
        return new AnswerTrace
        {
            TraceId = CurrentTrace.Id,
            StartedAt = _startedAt,
            Duration = clock.GetElapsedTime(_started),
            Outcome = outcome,
            Failure = failure,
            Problems = [.. _problems],
            Kind = Kind,
            Source = Source,
            ChosenBy = ChosenBy,
            HintFailure = HintFailure,
            Model = model,
            Temperature = Temperature,
            SummarisedMessages = SummarisedMessages,
            Versions = versions,
            Steps = [.. _steps],
            RefusedRewrites = [.. _refusedRewrites],
        };
    }
}
