using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Application.RunEvaluation;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Learning;

/// <summary>Asking all test questions and saving the score (design R4, section 9). How an answer is judged is in the domain tests.</summary>
public sealed class RunEvaluationTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);
    private static readonly AnswerSetup Setup = new("llama3.1:8b", 0.2, "p1", "2026.12", "f1", "b1");

    private readonly FakeLearning _learning = new();
    private readonly ScriptedAnswers _answers = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_answer_is_reported_as_it_comes_and_the_score_is_saved_at_the_end()
    {
        var (stock, leave) = (Add("stok oli?", "4 liter"), Add("sisa cuti?", "12 hari", before: "aturan cuti?"));
        _answers.Texts.Enqueue("Ada 4 liter.");
        _answers.Texts.Enqueue("14 hari.");

        var updates = await RunAsync(rounds: 1);

        Assert.Equal(new EvaluationStarted(Setup, 2, 1), updates[0]);
        Assert.Equal([(stock, true), (leave, false)], updates.OfType<AnswerJudged>().Select(judged => (judged.Question, judged.Result.IsRight)));
        Assert.Equal(new EvaluationEnded(FakeLearning.Number, 1, 2), updates[^1]);
        Assert.Equal([new("stok oli?"), new("sisa cuti?", "aturan cuti?")], _answers.Asked);

        var run = Assert.Single(_learning.Saved);
        Assert.Equal(("llama3.1:8b", 0.2, new RunVersions("p1", "2026.12", "f1", "b1"), T0), (run.Model, run.Temperature, run.Versions, run.StartedAt));
        Assert.Equal([(stock.Id, "Ada 4 liter."), (leave.Id, "14 hari.")], run.Results.Select(result => (result.TestQuestionId, result.Answer)));
        Assert.Equal([new Mistake(MistakeKind.MissingWords, "12 hari")], run.Results[1].Mistakes);
    }

    /// <summary>All questions, and then all again: the same question twice in a row says less about chance.</summary>
    [Fact]
    public async Task Every_round_asks_all_questions()
    {
        Add("a?", "x");
        Add("b?", "x");
        _answers.Texts.Enqueue("x");

        var updates = await RunAsync(rounds: 2);

        Assert.Equal(["a?", "b?", "a?", "b?"], _answers.Asked.Select(asked => asked.Question));
        Assert.Equal([1, 1, 2, 2], Assert.Single(_learning.Saved).Results.Select(result => result.Round));
        Assert.Equal(new EvaluationEnded(FakeLearning.Number, 4, 4), updates[^1]);
    }

    /// <summary>Such as when Ollama is down: it would read as if a change broke every answer.</summary>
    [Fact]
    public async Task Without_any_answer_nothing_is_saved()
    {
        Add("a?", "x");
        _answers.Texts.Enqueue(null);

        var updates = await RunAsync(rounds: 1);

        Assert.Equal([new Mistake(MistakeKind.NoAnswer, "Unavailable")], Assert.Single(updates.OfType<AnswerJudged>()).Result.Mistakes);
        Assert.Equal(new EvaluationEnded(null, 0, 1), updates[^1]);
        Assert.Empty(_learning.Saved);
    }

    [Fact]
    public async Task Without_questions_nothing_is_asked_or_saved()
    {
        Assert.Equal([new EvaluationStarted(Setup, 0, 3)], await RunAsync(rounds: 3));

        Assert.Empty(_answers.Asked);
        Assert.Empty(_learning.Saved);
    }

    /// <summary>A run takes minutes, and its page stays open meanwhile.</summary>
    [Fact]
    public async Task A_question_that_is_deleted_meanwhile_does_not_count()
    {
        var (kept, deleted) = (Add("a?", "x"), Add("b?", "x"));
        _answers.Texts.Enqueue("x");
        _answers.WhenAsked = () => _learning.Questions.Remove(deleted);

        var updates = await RunAsync(rounds: 1);

        Assert.Equal(kept.Id, Assert.Single(Assert.Single(_learning.Saved).Results).TestQuestionId);
        Assert.Equal(new EvaluationEnded(FakeLearning.Number, 1, 1), updates[^1]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(EvaluationRun.MaxRounds + 1)]
    public async Task Rounds_that_say_nothing_or_take_hours_are_refused(int rounds) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => RunAsync(rounds));

    private TestQuestion Add(string question, string mustSay, string? before = null)
    {
        var added = TestQuestion.Create(question, before, new SourceId("gudang"), new ExpectedWords(false, [mustSay], []), TestUser.New(), T0);
        _learning.Questions.Add(added);
        return added;
    }

    private async Task<List<EvaluationUpdate>> RunAsync(int rounds)
    {
        var handler = new RunEvaluationHandler(_answers, _learning, _learning, _learning, TestUser.New(), new FixedTimeProvider(T0));
        return await handler.Handle(new RunEvaluationCommand(rounds), Ct).ToListAsync(Ct);
    }

    private sealed class FakeLearning : ITestQuestionRepository, IEvaluationRunRepository, ILearningUnitOfWork
    {
        /// <summary>What a run is called that was not given a number by the database.</summary>
        public const int Number = 0;

        private readonly List<EvaluationRun> _added = [];

        public List<TestQuestion> Questions { get; } = [];

        public List<EvaluationRun> Saved { get; } = [];

        public void Add(EvaluationRun run) => _added.Add(run);

        public Task<IReadOnlyList<TestQuestion>> ListAllAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TestQuestion>>([.. Questions]);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saved.AddRange(_added);
            _added.Clear();
            return Task.CompletedTask;
        }

        public void Add(TestQuestion question) => throw new NotSupportedException();

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>The chat, as the module sees it. The last text repeats; <c>null</c> is a model server that is down.</summary>
    private sealed class ScriptedAnswers : ISender
    {
        public Queue<string?> Texts { get; } = new();

        public List<AskQuestionQuery> Asked { get; } = [];

        public Action WhenAsked { get; set; } = () => { };

        public ValueTask<TResponse> Send<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default) => query switch
        {
            AnswerSetupQuery => ValueTask.FromResult((TResponse)(object)Setup),
            AskQuestionQuery ask => ValueTask.FromResult((TResponse)(object)Answer(ask)),
            _ => throw Unexpected(query),
        };

        private AnswerGiven Answer(AskQuestionQuery question)
        {
            Asked.Add(question);
            WhenAsked();
            return (Texts.Count > 1 ? Texts.Dequeue() : Texts.Peek()) is { } text
                ? new AnswerGiven(AnswerEnding.Answered, text, "gudang")
                : new AnswerGiven(AnswerEnding.Failed, null, null, "Unavailable");
        }

        public ValueTask<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => throw Unexpected(request);

        public ValueTask<TResponse> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default) => throw Unexpected(command);

        public ValueTask<object?> Send(object message, CancellationToken cancellationToken = default) => throw Unexpected(message);

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamQuery<TResponse> query, CancellationToken cancellationToken = default) => throw Unexpected(query);

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw Unexpected(request);

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamCommand<TResponse> command, CancellationToken cancellationToken = default) => throw Unexpected(command);

        public IAsyncEnumerable<object?> CreateStream(object message, CancellationToken cancellationToken = default) => throw Unexpected(message);

        private static NotSupportedException Unexpected(object message) => new($"A run should not send {message.GetType().Name}.");
    }
}
