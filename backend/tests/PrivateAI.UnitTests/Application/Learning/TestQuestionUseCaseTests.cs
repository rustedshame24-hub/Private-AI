using PrivateAI.Learning.Application;
using PrivateAI.Learning.Application.CreateTestQuestion;
using PrivateAI.Learning.Application.ListTestQuestions;
using PrivateAI.Learning.Domain;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Learning;

/// <summary>Making a test question of an answer that was looked at. How answers to it are judged is in the domain tests.</summary>
public sealed class TestQuestionUseCaseTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeLearning _learning = new();
    private readonly TestUser _user = TestUser.New();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_question_and_the_decision_are_saved_together()
    {
        var id = await CreateAsync(Command(_learning.Reviewable));

        var question = Assert.Single(_learning.SavedQuestions);
        Assert.Equal((id, "stok oli?", "gudang", T0), (question.Id, question.Question, question.Source.Value, question.CreatedAt));
        Assert.Equal(["4 liter/empat liter"], question.MustSay);
        Assert.Equal(["40"], question.MustNotSay);
        var review = Assert.Single(_learning.SavedReviews);
        Assert.Equal((_learning.Reviewable, ReviewDecision.BecameTest, _user.UserId), (review.QuestionId, review.Decision, review.DecidedBy));
        Assert.Equal(1, _learning.SaveCount);
    }

    [Fact]
    public async Task Nothing_is_made_of_an_answer_there_is_no_reason_to_look_at()
    {
        Assert.Null(await CreateAsync(Command(Guid.CreateVersion7())));

        Assert.Empty(_learning.SavedQuestions);
        Assert.Empty(_learning.SavedReviews);
    }

    [Fact]
    public void What_can_be_asked_and_judged_is_accepted()
    {
        Assert.Null(Refused(Command(Guid.Empty)));
        Assert.Null(Refused(Command(Guid.Empty) with { MustSay = null, MustNotSay = null }));
        Assert.Null(Refused(Command(Guid.Empty) with { MustSay = [" ", null], MustBeNotFound = true }));
        Assert.Null(Refused(Command(Guid.Empty) with { Question = new string('a', TestQuestion.MaxQuestionLength) }));
    }

    [Fact]
    public void What_can_never_be_right_or_is_too_long_is_refused_with_its_field()
    {
        var command = Command(Guid.Empty);

        Assert.Equal("question", Refused(command with { Question = " " }));
        Assert.Equal("question", Refused(command with { Question = new string('a', TestQuestion.MaxQuestionLength + 1) }));
        Assert.Equal("before", Refused(command with { Before = new string('a', TestQuestion.MaxQuestionLength + 1) }));
        Assert.Equal("source", Refused(command with { Source = null }));
        Assert.Equal("source", Refused(command with { Source = "auto" }));
        Assert.Equal("mustSay", Refused(command with { MustBeNotFound = true }));
        Assert.Equal("mustSay", Refused(command with { MustSay = [" / "] }));
        Assert.Equal("mustSay", Refused(command with { MustSay = [new string('a', TestQuestion.MaxPhraseLength + 1)] }));
        Assert.Equal("mustNotSay", Refused(command with { MustNotSay = [.. Enumerable.Range(0, TestQuestion.MaxPhrases + 1).Select(number => $"{number}")] }));
    }

    [Theory]
    [InlineData(0, "limit")]
    [InlineData(201, "limit")]
    [InlineData(200, null)]
    [InlineData(null, null)]
    public void The_list_has_the_limit_of_every_list(int? limit, string? field) =>
        Assert.Equal(field, new ListTestQuestionsValidator().Validate(new ListTestQuestionsQuery(limit))?.Field);

    private static CreateTestQuestionCommand Command(Guid reviewed) =>
        new(reviewed, "stok oli?", null, "gudang", false, ["4 liter/empat liter"], ["40"]);

    private static string? Refused(CreateTestQuestionCommand command) => new CreateTestQuestionValidator().Validate(command)?.Field;

    private async Task<Guid?> CreateAsync(CreateTestQuestionCommand command) =>
        (await new CreateTestQuestionHandler(_learning, _learning, _learning, _learning, _user, new FixedTimeProvider(T0)).Handle(command, Ct)).Value;

    /// <summary>The ports of the module on lists. What is added is only kept when it is saved.</summary>
    private sealed class FakeLearning : IReviewReadOnlyRepository, IAnswerReviewRepository, ITestQuestionRepository, ILearningUnitOfWork
    {
        private readonly List<AnswerReview> _reviews = [];
        private readonly List<TestQuestion> _questions = [];

        /// <summary>The one question there is a reason to look at.</summary>
        public Guid Reviewable { get; } = Guid.CreateVersion7();

        public List<AnswerReview> SavedReviews { get; } = [];

        public List<TestQuestion> SavedQuestions { get; } = [];

        public int SaveCount { get; private set; }

        public void Add(AnswerReview review) => _reviews.Add(review);

        public void Add(TestQuestion question) => _questions.Add(question);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCount++;
            SavedReviews.AddRange(_reviews);
            SavedQuestions.AddRange(_questions);
            _reviews.Clear();
            _questions.Clear();
            return Task.CompletedTask;
        }

        Task<AnswerWithTrace?> IReviewReadOnlyRepository.GetAsync(Guid questionId, CancellationToken cancellationToken) =>
            Task.FromResult(questionId == Reviewable
                ? new AnswerWithTrace(new AnswerToReview(questionId, Guid.CreateVersion7(), null, T0, "stok oli?", "gudang", [ReviewReason.RatedWrong]), null)
                : null);

        Task<AnswerReview?> IAnswerReviewRepository.GetAsync(Guid questionId, CancellationToken cancellationToken) =>
            Task.FromResult(SavedReviews.Find(review => review.QuestionId == questionId));

        public Task<IReadOnlyList<AnswerToReview>> ListAsync(ReviewReason? reason, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CheckMarkTally> TallyCheckMarksAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<TestQuestion>> ListAllAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
