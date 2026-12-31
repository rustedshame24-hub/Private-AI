using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PrivateAI.Chat.Domain;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// <see cref="IReviewReadOnlyRepository"/> on PostgreSQL via EF Core. Every query starts from the conversations, so their filters
/// by owner and tenant apply. It turns what the Chat module saved into what the Learning module shows.
/// </summary>
internal sealed class ReviewReadOnlyRepository(ChatDbContext db) : IReviewReadOnlyRepository
{
    public async Task<IReadOnlyList<AnswerToReview>> ListAsync(ReviewReason? reason, int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        var open =
            from row in WithAReason()
            join review in db.AnswerReviews on row.Question.Id equals review.QuestionId into reviews
            from review in reviews.DefaultIfEmpty()
            where review == null || (row.Verdict == RatingVerdict.Wrong && row.RatedAt > review.DecidedAt)
            select row;

        var rows = await WithReason(open, reason)
            .OrderByDescending(row => row.Question.CreatedAt)
            .ThenByDescending(row => row.Question.Id)
            .Take(limit)
            .Select(Read)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(ToAnswer)];
    }

    public async Task<AnswerWithTrace?> GetAsync(Guid questionId, CancellationToken cancellationToken)
    {
        var found = await WithAReason()
            .Where(row => row.Question.Id == questionId)
            .Select(Read)
            .SingleOrDefaultAsync(cancellationToken);

        return found is null
            ? null
            : new AnswerWithTrace(
                ToAnswer(found),
                found.Trace is { } trace ? ToDetails(trace, found.StandaloneQuestion) : null,
                found.Trace?.Kind is MessageKind.FollowUp or MessageKind.Unclear ? await QuestionBeforeAsync(found, cancellationToken) : null);
    }

    private Task<string?> QuestionBeforeAsync(Found found, CancellationToken cancellationToken)
    {
        var messages = db.Conversations.AsNoTracking()
            .Where(conversation => conversation.Id == found.ConversationId)
            .SelectMany(conversation => conversation.Messages);
        return messages
            .Where(message => message.Role == MessageRole.User
                && message.Sequence < messages.Where(question => question.Id == found.QuestionId).Select(question => question.Sequence).Single())
            .OrderByDescending(message => message.Sequence)
            .Select(message => message.StandaloneQuestion ?? message.Content)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<CheckMarkTally> TallyCheckMarksAsync(CancellationToken cancellationToken)
    {
        var verdicts = await Questions()
            .Where(row => row.Question.Trace!.Problems.Contains(AnswerProblem.NeedsCheck))
            .GroupBy(row => row.Verdict)
            .Select(group => new { Verdict = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        int Rated(RatingVerdict verdict) => verdicts.Where(group => group.Verdict == verdict).Sum(group => group.Count);
        return new CheckMarkTally(verdicts.Sum(group => group.Count), Rated(RatingVerdict.Right), Rated(RatingVerdict.Wrong));
    }

    /// <summary>Every question, with the message right after it when that is its reply.</summary>
    private IQueryable<Row> Questions() =>
        from conversation in db.Conversations.AsNoTracking()
        from question in conversation.Messages
        where question.Role == MessageRole.User
        from reply in conversation.Messages
            .Where(message => message.Role == MessageRole.Assistant && message.Sequence == question.Sequence + 1)
            .DefaultIfEmpty()
        select new Row
        {
            Question = question,
            ReplyId = (Guid?)reply.Id,
            ReplySource = reply.AnswerSource,
            Verdict = (RatingVerdict?)reply.Rating!.Verdict,
            RatedAt = (DateTimeOffset?)reply.Rating!.RatedAt,
        };

    /// <summary>What the user says comes before what code recognised.</summary>
    private IQueryable<Row> WithAReason() =>
        Questions().Where(row =>
            row.Verdict == RatingVerdict.Wrong || (row.Verdict == null && row.Question.Trace!.Problems.Any()));

    private static IQueryable<Row> WithReason(IQueryable<Row> rows, ReviewReason? reason)
    {
        if (reason is null)
        {
            return rows;
        }

        if (reason == ReviewReason.RatedWrong)
        {
            return rows.Where(row => row.Verdict == RatingVerdict.Wrong);
        }

        var problem = Problems.Single(pair => pair.Value == reason).Key;
        return rows.Where(row => row.Question.Trace!.Problems.Contains(problem));
    }

    private static readonly Expression<Func<Row, Found>> Read = row => new Found(
        row.Question.Id,
        row.Question.ConversationId,
        row.ReplyId,
        row.Question.CreatedAt,
        row.Question.Content,
        row.Question.StandaloneQuestion,
        row.ReplySource,
        row.Verdict,
        row.Question.Trace);

    private static readonly Dictionary<AnswerProblem, ReviewReason> Problems = new()
    {
        [AnswerProblem.NotFound] = ReviewReason.NotFound,
        [AnswerProblem.ToolFailed] = ReviewReason.ToolFailed,
        [AnswerProblem.NeedsCheck] = ReviewReason.NeedsCheck,
        [AnswerProblem.NoAnswer] = ReviewReason.NoAnswer,
    };

    private static AnswerToReview ToAnswer(Found found) =>
        new(
            found.QuestionId,
            found.ConversationId,
            found.ReplyId,
            found.AskedAt,
            found.Question,
            (found.ReplySource ?? found.Trace?.Source)?.Value,
            [
                .. found.Verdict == RatingVerdict.Wrong ? [ReviewReason.RatedWrong] : Array.Empty<ReviewReason>(),
                .. (found.Trace?.Problems ?? []).Select(problem => Problems[problem]),
            ]);

    private static TraceDetails ToDetails(AnswerTrace trace, string? standaloneQuestion) =>
        new(
            trace.TraceId,
            EnumCode.Of(trace.Outcome),
            trace.Failure,
            trace.Kind is { } kind ? EnumCode.Of(kind) : null,
            standaloneQuestion,
            trace.Source?.Value,
            trace.ChosenBy is { } chosenBy ? EnumCode.Of(chosenBy) : null,
            trace.HintFailure,
            trace.Model,
            trace.Temperature,
            new TraceVersions(trace.Versions.Prompts, trace.Versions.Configuration, trace.Versions.Fingerprint, trace.Versions.Build),
            trace.Duration,
            [.. trace.Steps.Select(step => new TraceStep(EnumCode.Of(step.Kind), step.Duration, step.PromptTokens, step.CompletionTokens))],
            [.. trace.RefusedRewrites.Select(rewrite => new TraceRewrite(rewrite.Text, [.. rewrite.Problems.Select(EnumCode.Of)]))]);

    /// <summary>What the queries filter and sort by.</summary>
    private sealed class Row
    {
        public required Message Question { get; init; }

        public Guid? ReplyId { get; init; }

        public SourceId? ReplySource { get; init; }

        public RatingVerdict? Verdict { get; init; }

        public DateTimeOffset? RatedAt { get; init; }
    }

    /// <summary>What they read.</summary>
    private sealed record Found(
        Guid QuestionId,
        Guid ConversationId,
        Guid? ReplyId,
        DateTimeOffset AskedAt,
        string Question,
        string? StandaloneQuestion,
        SourceId? ReplySource,
        RatingVerdict? Verdict,
        AnswerTrace? Trace);
}
