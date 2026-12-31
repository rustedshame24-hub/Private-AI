using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Persistence;

/// <summary>
/// Which answers are to be looked at (design R4, section 8), read from what the chat saved. Every test has users of its own, so
/// it sees its own answers only.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ReviewRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(12, 3, TimeSpan.FromSeconds(1));

    private readonly FixedUser _user = FixedUser.New();
    private readonly List<ServiceProvider> _services = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (var services in _services)
        {
            await services.DisposeAsync();
        }
    }

    [Fact]
    public async Task Every_problem_is_listed_under_its_own_reason_latest_question_first()
    {
        postgres.SkipIfUnavailable();
        var conversation = Start("stok oli?");
        Answer(conversation, 0, "Ada 4.");
        Ask(conversation, 1, "SOP mesin M-77?");
        Answer(conversation, 1, "Tidak ditemukan.", AnswerOutcome.NotFound, AnswerProblem.NotFound);
        Ask(conversation, 2, "siapa yang sakit?");
        Answer(conversation, 2, "Sistemnya tidak bisa dihubungi.", AnswerOutcome.Answered, AnswerProblem.ToolFailed);
        Ask(conversation, 3, "tekanan M-05?");
        Answer(conversation, 3, "1.450 bar [1].", AnswerOutcome.Answered, AnswerProblem.NeedsCheck);
        Ask(conversation, 4, "halo?");
        conversation.TraceLastQuestion(Trace(AnswerOutcome.Failed, AnswerProblem.NoAnswer));
        Ask(conversation, 5, "cerita panjang");
        conversation.TraceLastQuestion(Trace(AnswerOutcome.Stopped));
        await SaveAsync(conversation);

        var all = await ListAsync();

        Assert.Equal(["halo?", "tekanan M-05?", "siapa yang sakit?", "SOP mesin M-77?"], all.Select(answer => answer.Question));
        Assert.Equal(
            [ReviewReason.NoAnswer, ReviewReason.NeedsCheck, ReviewReason.ToolFailed, ReviewReason.NotFound],
            all.Select(answer => Assert.Single(answer.Reasons)));
        Assert.Equal([null, true, true, true], all.Select(answer => answer.ReplyId is null ? null : (bool?)true));
        Assert.All(all, answer => Assert.Equal(conversation.Id, answer.ConversationId));
        foreach (var answer in all)
        {
            Assert.Equal(answer.QuestionId, Assert.Single(await ListAsync(answer.Reasons[0])).QuestionId);
        }

        Assert.Equal("halo?", Assert.Single(await ListAsync(limit: 1)).Question);
    }

    /// <summary>The user knows better than the code that marked it.</summary>
    [Fact]
    public async Task What_the_user_says_comes_before_what_code_recognised()
    {
        postgres.SkipIfUnavailable();
        var conversation = Start("tekanan M-05?");
        var marked = Answer(conversation, 0, "1.450 bar [1].", AnswerOutcome.Answered, AnswerProblem.NeedsCheck);
        Ask(conversation, 1, "stok oli?");
        var fine = Answer(conversation, 1, "Ada 4.");
        conversation.RateReply(marked.Id, RatingVerdict.Right, null, null, T0.AddHours(1));
        conversation.RateReply(fine.Id, RatingVerdict.Wrong, RatingReason.WrongData, null, T0.AddHours(1));
        await SaveAsync(conversation);

        var wrong = Assert.Single(await ListAsync());
        Assert.Equal(("stok oli?", fine.Id), (wrong.Question, wrong.ReplyId));
        Assert.Equal([ReviewReason.RatedWrong], wrong.Reasons);
        Assert.Equal(new CheckMarkTally(1, 1, 0), await ReadAsync(answers => answers.TallyCheckMarksAsync(Ct)));

        await RateAsync(conversation.Id, marked.Id, RatingVerdict.Wrong, T0.AddHours(2));
        var both = (await ListAsync())[1];
        Assert.Equal([ReviewReason.RatedWrong, ReviewReason.NeedsCheck], both.Reasons);
        Assert.Equal(both.QuestionId, Assert.Single(await ListAsync(ReviewReason.NeedsCheck)).QuestionId);
        Assert.Equal(new CheckMarkTally(1, 0, 1), await ReadAsync(answers => answers.TallyCheckMarksAsync(Ct)));
    }

    /// <summary>Answers from before traces were kept can be rated too; there is just nothing to show about how they were made.</summary>
    [Fact]
    public async Task An_answer_without_a_trace_is_listed_when_it_is_rated_wrong()
    {
        postgres.SkipIfUnavailable();
        var conversation = Start("stok oli?");
        var reply = conversation.AddAssistantMessage("Ada 4.", "model", Stats, T0.AddSeconds(2), answerSource: new SourceId("gudang"));
        await SaveAsync(conversation);
        Assert.Empty(await ListAsync());

        await RateAsync(conversation.Id, reply.Id, RatingVerdict.Wrong, T0.AddHours(1));

        var answer = Assert.Single(await ListAsync());
        Assert.Equal("gudang", answer.Source);
        var details = await ReadAsync(answers => answers.GetAsync(answer.QuestionId, Ct));
        Assert.Null(details!.Trace);
    }

    [Fact]
    public async Task A_decided_answer_comes_back_only_when_it_is_rated_wrong_after_that()
    {
        postgres.SkipIfUnavailable();
        var conversation = Start("tekanan M-05?");
        var reply = Answer(conversation, 0, "1.450 bar [1].", AnswerOutcome.Answered, AnswerProblem.NeedsCheck);
        conversation.RateReply(reply.Id, RatingVerdict.Wrong, null, null, T0.AddHours(1));
        await SaveAsync(conversation);

        await DecideAsync(conversation.Messages[0].Id, ReviewDecision.Done, T0.AddHours(2));
        Assert.Empty(await ListAsync());
        Assert.NotNull(await ReadAsync(answers => answers.GetAsync(conversation.Messages[0].Id, Ct))); // it can be decided about again

        await RateAsync(conversation.Id, reply.Id, RatingVerdict.Wrong, T0.AddHours(3)); // the same as before: nothing new
        Assert.Empty(await ListAsync());

        await RateAsync(conversation.Id, reply.Id, RatingVerdict.Wrong, T0.AddHours(4), "1.350 bar.");
        Assert.Single(await ListAsync());

        await DecideAsync(conversation.Messages[0].Id, ReviewDecision.Ignored, T0.AddHours(5));
        Assert.Empty(await ListAsync());
    }

    [Fact]
    public async Task The_trace_of_an_answer_is_read_in_the_words_of_the_api()
    {
        postgres.SkipIfUnavailable();
        var conversation = Start("absensi Produksi minggu lalu");
        Answer(conversation, 0, "Ada 4.");
        Ask(conversation, 1, "kalau Gudang?");
        conversation.AnswerLastMessageAs("absensi Gudang minggu lalu");
        conversation.AddAssistantMessage("Tidak bisa.", "model", Stats, T0.AddMinutes(1).AddSeconds(5), answerSource: new SourceId("gudang"));
        conversation.TraceLastQuestion(new AnswerTrace
        {
            TraceId = "0123456789abcdef0123456789abcdef",
            StartedAt = T0,
            Duration = TimeSpan.FromSeconds(4.5),
            Outcome = AnswerOutcome.Answered,
            Problems = [AnswerProblem.ToolFailed],
            Kind = MessageKind.FollowUp,
            Source = new SourceId("gudang"),
            ChosenBy = AnswerSourceChosenBy.Conversation,
            Model = "model",
            Temperature = 0.1,
            Versions = new AnswerVersions("p1", "2", "f1", "b1"),
            Steps = [new(AnswerStepKind.Rewrite, TimeSpan.FromSeconds(1.5), 100, 9), new(AnswerStepKind.RunTool, TimeSpan.FromSeconds(3))],
            RefusedRewrites = [new("absensi Gudang", [RewriteProblemKind.LostPeriod])],
        });
        await SaveAsync(conversation);

        var trace = (await ReadAsync(answers => answers.GetAsync(conversation.Messages[2].Id, Ct)))!.Trace!;

        Assert.Equal(
            ("answered", "followUp", "absensi Gudang minggu lalu", "gudang", "conversation", TimeSpan.FromSeconds(4.5)),
            (trace.Outcome, trace.MessageKind, trace.Question, trace.Source, trace.ChosenBy, trace.Duration));
        Assert.Equal(new TraceVersions("p1", "2", "f1", "b1"), trace.Versions);
        Assert.Equal([new("rewrite", TimeSpan.FromSeconds(1.5), 100, 9), new("runTool", TimeSpan.FromSeconds(3), 0, 0)], trace.Steps);
        var refused = Assert.Single(trace.RefusedRewrites);
        Assert.Equal("absensi Gudang", refused.Text);
        Assert.Equal(["lostPeriod"], refused.Problems);
    }

    /// <summary>A test question made of a follow-up needs the question it goes on from, with everything that one took from before.</summary>
    [Theory]
    [InlineData(MessageKind.FollowUp, "absensi Gudang minggu lalu")]
    [InlineData(MessageKind.New, null)]
    public async Task The_question_a_follow_up_goes_on_from_is_read_with_it(MessageKind kind, string? expected)
    {
        postgres.SkipIfUnavailable();
        var conversation = Start("absensi Produksi minggu lalu");
        Answer(conversation, 0, "Ada 4.");
        Ask(conversation, 1, "kalau Gudang?");
        conversation.AnswerLastMessageAs("absensi Gudang minggu lalu");
        Answer(conversation, 1, "Ada 2.");
        Ask(conversation, 2, "siapa saja?");
        conversation.TraceLastQuestion(Trace(AnswerOutcome.Failed, kind, AnswerProblem.NoAnswer));
        await SaveAsync(conversation);

        var answer = await ReadAsync(answers => answers.GetAsync(conversation.Messages[^1].Id, Ct));

        Assert.Equal(expected, answer!.GoesOnFrom);
    }

    [Fact]
    public async Task Only_the_owner_of_a_conversation_sees_its_answers()
    {
        postgres.SkipIfUnavailable();
        var conversation = Start("Rahasia Ani");
        Answer(conversation, 0, "Tidak ditemukan.", AnswerOutcome.NotFound, AnswerProblem.NotFound, AnswerProblem.NeedsCheck);
        await SaveAsync(conversation);

        foreach (var other in new[] { _user.Colleague(), FixedUser.New() })
        {
            Assert.Empty(await ReadAsync(answers => answers.ListAsync(null, 50, Ct), other));
            Assert.Null(await ReadAsync(answers => answers.GetAsync(conversation.Messages[0].Id, Ct), other));
            Assert.Equal(new CheckMarkTally(0, 0, 0), await ReadAsync(answers => answers.TallyCheckMarksAsync(Ct), other));
        }
    }

    [Fact]
    public async Task Deleting_a_conversation_deletes_what_was_decided_about_its_answers()
    {
        postgres.SkipIfUnavailable();
        var conversation = Start("SOP mesin M-77?");
        Answer(conversation, 0, "Tidak ditemukan.", AnswerOutcome.NotFound, AnswerProblem.NotFound);
        await SaveAsync(conversation);
        var question = conversation.Messages[0].Id;
        await DecideAsync(question, ReviewDecision.Done, T0.AddHours(1));
        Assert.NotNull(await InScopeAsync(services => services.GetRequiredService<IAnswerReviewRepository>().GetAsync(question, Ct)));

        Assert.True(await InScopeAsync(services => services.GetRequiredService<IConversationRepository>().DeleteAsync(conversation.Id, Ct)));

        Assert.Null(await InScopeAsync(services => services.GetRequiredService<IAnswerReviewRepository>().GetAsync(question, Ct)));
    }

    // --- What was said ---

    private Conversation Start(string question) => Conversation.Start(_user.UserId, _user.TenantId, question, T0);

    private static void Ask(Conversation conversation, int minute, string question) => conversation.AddUserMessage(question, T0.AddMinutes(minute));

    private static Message Answer(
        Conversation conversation, int minute, string text, AnswerOutcome outcome = AnswerOutcome.Answered, params AnswerProblem[] problems)
    {
        var reply = conversation.AddAssistantMessage(text, "model", Stats, T0.AddMinutes(minute).AddSeconds(5));
        conversation.TraceLastQuestion(Trace(outcome, problems));
        return reply;
    }

    private static AnswerTrace Trace(AnswerOutcome outcome, params AnswerProblem[] problems) => Trace(outcome, null, problems);

    private static AnswerTrace Trace(AnswerOutcome outcome, MessageKind? kind, params AnswerProblem[] problems) => new()
    {
        Kind = kind,
        StartedAt = T0,
        Duration = TimeSpan.FromSeconds(1),
        Outcome = outcome,
        Problems = problems,
        Model = "model",
        Versions = new AnswerVersions("p", "1", "f", "b"),
    };

    // --- Each in a scope of its own, like a request ---

    private Task SaveAsync(Conversation conversation) => InScopeAsync(async services =>
    {
        services.GetRequiredService<IConversationRepository>().Add(conversation);
        await services.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);
        return true;
    });

    private Task RateAsync(Guid conversationId, Guid reply, RatingVerdict verdict, DateTimeOffset now, string? correction = null) => InScopeAsync(async services =>
    {
        var conversation = await services.GetRequiredService<IConversationRepository>().GetAsync(conversationId, Ct);
        conversation!.RateReply(reply, verdict, null, correction, now);
        await services.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);
        return true;
    });

    private Task DecideAsync(Guid question, ReviewDecision decision, DateTimeOffset now) => InScopeAsync(async services =>
    {
        var reviews = services.GetRequiredService<IAnswerReviewRepository>();
        if (await reviews.GetAsync(question, Ct) is { } review)
        {
            review.DecideAgain(decision, _user, now);
        }
        else
        {
            reviews.Add(AnswerReview.Of(question, decision, _user, now));
        }

        await services.GetRequiredService<ILearningUnitOfWork>().SaveChangesAsync(Ct);
        return true;
    });

    private Task<IReadOnlyList<AnswerToReview>> ListAsync(ReviewReason? reason = null, int limit = 50) =>
        ReadAsync(answers => answers.ListAsync(reason, limit, Ct));

    private Task<T> ReadAsync<T>(Func<IReviewReadOnlyRepository, Task<T>> read, FixedUser? user = null) =>
        InScopeAsync(services => read(services.GetRequiredService<IReviewReadOnlyRepository>()), user);

    private async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> work, FixedUser? user = null)
    {
        var services = PostgresFixture.BuildServices(postgres.ConnectionString, user ?? _user);
        _services.Add(services);
        await using var scope = services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }
}
