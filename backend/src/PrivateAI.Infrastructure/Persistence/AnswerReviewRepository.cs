using Microsoft.EntityFrameworkCore;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IAnswerReviewRepository"/> on PostgreSQL via EF Core.</summary>
internal sealed class AnswerReviewRepository(ChatDbContext db) : IAnswerReviewRepository
{
    public Task<AnswerReview?> GetAsync(Guid questionId, CancellationToken cancellationToken) =>
        db.AnswerReviews.SingleOrDefaultAsync(review => review.QuestionId == questionId, cancellationToken);

    public void Add(AnswerReview review) => db.AnswerReviews.Add(review);
}
