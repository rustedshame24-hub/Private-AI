using PrivateAI.Learning.Application;
using PrivateAI.Learning.Application.DecideReview;
using PrivateAI.Learning.Application.GetAnswerToReview;
using PrivateAI.Learning.Application.ListAnswersToReview;
using PrivateAI.Learning.Domain;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Learning;

/// <summary>Listing the answers to look at, and deciding about one. Which answers those are is tested on PostgreSQL.</summary>
public sealed class ReviewTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeReviews _reviews = new();
    private readonly TestUser _user = TestUser.New();
    private readonly FixedTimeProvider _clock = new(T0);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- The list ---

    [Theory]
    [InlineData(null, null, null, 50)]
    [InlineData("needsCheck", 7, ReviewReason.NeedsCheck, 7)]
    public async Task The_list_is_read_with_the_reason_and_the_number_asked_for(string? reason, int? limit, ReviewReason? expectedReason, int expectedLimit)
    {
        _reviews.Answers.Add(SomeAnswer());

        var list = (await new ListAnswersToReviewHandler(_reviews).Handle(new ListAnswersToReviewQuery(reason, limit), Ct)).Value;

        Assert.Equal((expectedReason, expectedLimit), _reviews.LastList);
        Assert.Equal(_reviews.Answers, list.Answers);
        Assert.Equal(new CheckMarkTally(5, 3, 1), list.CheckMarks);
    }

    [Theory]
    [InlineData("salah", null, "reason")]
    [InlineData("RatedWrong", null, "reason")]
    [InlineData("0", null, "reason")]
    [InlineData("ratedWrong", 0, "limit")]
    [InlineData(null, 201, "limit")]
    [InlineData("ratedWrong", 200, null)]
    [InlineData("notFound", null, null)]
    [InlineData("toolFailed", null, null)]
    [InlineData("noAnswer", null, null)]
    public void A_list_is_refused_for_an_unknown_reason_or_too_many_rows(string? reason, int? limit, string? field) =>
        Assert.Equal(field, new ListAnswersToReviewValidator().Validate(new ListAnswersToReviewQuery(reason, limit))?.Field);

    [Fact]
    public async Task An_answer_without_a_reason_to_look_at_it_is_not_found() =>
        Assert.Null(await new GetAnswerToReviewHandler(_reviews).Handle(new GetAnswerToReviewQuery(Guid.CreateVersion7()), Ct));

    // --- The decision ---

    [Fact]
    public async Task A_decision_keeps_who_made_it_and_when()
    {
        var answer = SomeAnswer();
        _reviews.Answers.Add(answer);

        Assert.True(await DecideAsync(answer.QuestionId, "done"));

        var review = Assert.Single(_reviews.Saved);
        Assert.Equal(
            (answer.QuestionId, ReviewDecision.Done, _user.UserId, _user.TenantId, T0),
            (review.QuestionId, review.Decision, review.DecidedBy, review.TenantId, review.DecidedAt));
    }

    /// <summary>One that was rated wrong after its decision is on the list again, and gets a new one in place of the old.</summary>
    [Fact]
    public async Task Deciding_again_replaces_the_decision()
    {
        var answer = SomeAnswer();
        _reviews.Answers.Add(answer);
        await DecideAsync(answer.QuestionId, "done");
        _clock.Now = T0.AddHours(1);

        Assert.True(await DecideAsync(answer.QuestionId, "ignored"));

        var review = Assert.Single(_reviews.Saved);
        Assert.Equal((ReviewDecision.Ignored, T0.AddHours(1)), (review.Decision, review.DecidedAt));
    }

    [Fact]
    public async Task Nothing_is_decided_about_an_answer_there_is_no_reason_to_look_at()
    {
        Assert.False(await DecideAsync(Guid.CreateVersion7(), "done"));
        Assert.Empty(_reviews.Saved);
    }

    [Theory]
    [InlineData("done", null)]
    [InlineData("ignored", null)]
    [InlineData("becameTest", "decision")] // comes with the question itself
    [InlineData("selesai", "decision")]
    [InlineData("1", "decision")]
    [InlineData(null, "decision")]
    public void Only_a_decision_there_is_is_accepted(string? decision, string? field) =>
        Assert.Equal(field, new DecideReviewValidator().Validate(new DecideReviewCommand(Guid.CreateVersion7(), decision))?.Field);

    private static AnswerToReview SomeAnswer() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), T0, "Stok oli?", "gudang", [ReviewReason.RatedWrong]);

    private async Task<bool> DecideAsync(Guid questionId, string decision) =>
        (await new DecideReviewHandler(_reviews, _reviews, _reviews, _user, _clock).Handle(new DecideReviewCommand(questionId, decision), Ct)).Value;

    /// <summary>The ports of the module on lists. A decision is only kept when it is saved.</summary>
    private sealed class FakeReviews : IReviewReadOnlyRepository, IAnswerReviewRepository, ILearningUnitOfWork
    {
        private readonly List<AnswerReview> _added = [];

        public List<AnswerToReview> Answers { get; } = [];

        public List<AnswerReview> Saved { get; } = [];

        public (ReviewReason?, int) LastList { get; private set; }

        public Task<IReadOnlyList<AnswerToReview>> ListAsync(ReviewReason? reason, int limit, CancellationToken cancellationToken)
        {
            LastList = (reason, limit);
            return Task.FromResult<IReadOnlyList<AnswerToReview>>(Answers);
        }

        public Task<CheckMarkTally> TallyCheckMarksAsync(CancellationToken cancellationToken) => Task.FromResult(new CheckMarkTally(5, 3, 1));

        Task<AnswerWithTrace?> IReviewReadOnlyRepository.GetAsync(Guid questionId, CancellationToken cancellationToken) =>
            Task.FromResult(Answers.Find(answer => answer.QuestionId == questionId) is { } answer ? new AnswerWithTrace(answer, null) : null);

        Task<AnswerReview?> IAnswerReviewRepository.GetAsync(Guid questionId, CancellationToken cancellationToken) =>
            Task.FromResult(Saved.Find(review => review.QuestionId == questionId));

        public void Add(AnswerReview review) => _added.Add(review);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saved.AddRange(_added);
            _added.Clear();
            return Task.CompletedTask;
        }
    }
}
