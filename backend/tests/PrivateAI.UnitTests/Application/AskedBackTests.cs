using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// A message that may be a new question or a follow-up: the reply asks which, and the next message may be a letter (design R2e,
/// section 6). Over a source the application has never heard of.
/// </summary>
public sealed class AskedBackTests
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";
    private const string Earlier = "pesanan rak R-07 minggu lalu";
    private const string Message = "mana yang tertunda?";
    private const string Completed = "pesanan rak R-07 minggu lalu mana yang tertunda?";
    private const string Asked =
        "Maksudnya yang mana?\nA. Pesanan rak R-07 minggu lalu mana yang tertunda?\nB. Mana yang tertunda minggu lalu, dari semua pesanan?\n\n" +
        "Ketik A atau B, atau tulis pertanyaan lain.";

    private static readonly SourceId Orders = new("pesanan");
    private static readonly GenerationStats Stats = new(300, 20, TimeSpan.FromSeconds(1));
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private readonly StubToolbox _tools = new("daftar_pesanan", "3 pesanan");
    private readonly Conversation _conversation = Conversation.Start(Earlier, Now);
    private RecordingRewriteLog? _log;

    public AskedBackTests()
    {
        _conversation.AddAssistantMessage("Ada 12.", Model, Stats, Now, answerSource: Orders);
        _conversations.Seed(_conversation);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Asking ---

    [Fact]
    public async Task An_unclear_message_is_answered_with_the_questions_it_may_mean()
    {
        var model = ScriptedChatModel.Rounds(Picked(), Says(Completed));

        var updates = await AskAsync(model, Message);

        Assert.Equal([Asked], updates.OfType<ReplyText>().Select(text => text.Text));
        var reply = Assert.IsType<ReplyFinished>(updates[^1]).AssistantMessage;
        Assert.Equal((Asked, Orders, Model), (reply.Content, reply.AnswerSource, reply.Model));
        Assert.Equal(
            [new("A", "Pesanan rak R-07 minggu lalu mana yang tertunda?"), new("B", "Mana yang tertunda minggu lalu, dari semua pesanan?")], reply.Choices);

        // The picker and the rewrite, and no more: the text is written by code, and nothing is looked up.
        Assert.Equal(2, model.Requests.Count);
        Assert.Equal(600, reply.Stats!.PromptTokens);
        Assert.Empty(_tools.Calls);
        Assert.Null(_conversation.Messages[^2].StandaloneQuestion); // it was not answered as any question yet
        Assert.Equal(new RewriteRun(MessageKind.Unclear, RewriteOutcome.Used, [], AskedBack: true), LastRun, SameRun);
    }

    /// <summary>"Oke" is completed with nothing: there is one question, or none, and nothing to choose.</summary>
    [Fact]
    public async Task A_message_that_asks_for_nothing_is_not_asked_about()
    {
        var model = ScriptedChatModel.Rounds(Picked(), Says("Oke sip."), Says("Ada 3."));

        var updates = await AskAsync(model, "oke sip");

        Assert.Null(Assert.IsType<ReplyFinished>(updates[^1]).AssistantMessage.Choices);
        Assert.Equal("Oke sip.", model.Requests[2].Messages[^1].Content);
        Assert.False(LastRun.AskedBack);
    }

    /// <summary>
    /// Measured with llama3.1:8b: after "work order M-03 yang masih terbuka", "mana yang prioritas tinggi?" came back as it was,
    /// or without M-03. Both choices then ask the same, so the model has to bring along what the earlier question said.
    /// </summary>
    [Theory]
    [InlineData(Message, "it is the last message unchanged")]
    [InlineData("mana yang tertunda minggu lalu?", "it lost \"R-07\" of the earlier message")]
    public async Task The_first_choice_has_what_the_earlier_question_said(string first, string problem)
    {
        _tools.Refuses[Message] = ["it is the last message unchanged"];
        var model = ScriptedChatModel.Rounds(Picked(), Says(first), Says(Completed));

        var updates = await AskAsync(model, Message);

        Assert.Contains(problem, model.Requests[2].Messages[^1].Content, StringComparison.Ordinal);
        Assert.Equal([Asked], updates.OfType<ReplyText>().Select(text => text.Text));
        Assert.Equal((RewriteOutcome.UsedAfterRefusal, true), (LastRun.Outcome, LastRun.AskedBack));
    }

    /// <summary>
    /// The user is asked all the same: measured, a small model sometimes fails twice, and answering then leaves out what the
    /// earlier question said without a word.
    /// </summary>
    [Theory]
    [InlineData("mana yang tertunda minggu lalu?", "pesanan mana yang tertunda?")]
    [InlineData("mana yang tertunda minggu lalu?", "")]
    public async Task The_code_writes_the_first_choice_when_the_model_cannot(string first, string second)
    {
        var model = ScriptedChatModel.Rounds(Picked(), Says(first), Says(second));

        var updates = await AskAsync(model, Message);

        Assert.Equal(
            ["Mana yang tertunda, dari pesanan rak R-07 minggu lalu?", "Mana yang tertunda minggu lalu, dari semua pesanan?"],
            Assert.IsType<ReplyFinished>(updates[^1]).AssistantMessage.Choices!.Select(choice => choice.Question));
        Assert.Equal((MessageKind.Unclear, RewriteOutcome.RefusedTwice, true), (LastRun.Kind, LastRun.Outcome, LastRun.AskedBack));
    }

    // --- Choosing ---

    [Theory]
    [InlineData("a", "Pesanan rak R-07 minggu lalu mana yang tertunda?")]
    [InlineData("B.", "Mana yang tertunda minggu lalu, dari semua pesanan?")]
    [InlineData("yang b aja", "Mana yang tertunda minggu lalu, dari semua pesanan?")]
    public async Task The_letter_is_answered_as_its_question_without_a_picker_or_a_rewrite(string letter, string question)
    {
        await AskAsync(ScriptedChatModel.Rounds(Picked(), Says(Completed)), Message);
        var model = ScriptedChatModel.Rounds(Says("Ada 3."));

        var updates = await AskAsync(model, letter);

        Assert.Equal(new ReplySourceChosen(Orders, AnswerSourceChosenBy.Conversation, "Pesanan"), updates[0]);
        Assert.Equal(question, Assert.Single(model.Requests).Messages[^1].Content);
        Assert.Equal((letter, question), (_conversation.Messages[^2].Content, _conversation.Messages[^2].StandaloneQuestion));
        Assert.Equal((MessageKind.Choice, RewriteOutcome.NotNeeded), (LastRun.Kind, LastRun.Outcome));
    }

    [Fact]
    public async Task A_follow_up_of_a_choice_goes_on_from_its_question()
    {
        await AskAsync(ScriptedChatModel.Rounds(Picked(), Says(Completed)), Message);
        await AskAsync(ScriptedChatModel.Rounds(Says("Ada 3.")), "b");
        var model = ScriptedChatModel.Rounds(Says("bikin pie mana yang tertunda minggu lalu, dari semua pesanan"), Says("Ini."));

        await AskAsync(model, "bikin pie");

        Assert.Contains("User: Mana yang tertunda minggu lalu, dari semua pesanan?\n", model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
    }

    /// <summary>Nobody has to choose. "Yang rak R-12 aja" then goes on from the first choice, the one that has everything.</summary>
    [Fact]
    public async Task Any_other_message_goes_on_from_the_first_choice()
    {
        await AskAsync(ScriptedChatModel.Rounds(Picked(), Says(Completed)), Message);
        var model = ScriptedChatModel.Rounds(Says("pesanan rak R-12 minggu lalu mana yang tertunda?"), Says("Ada 1."));

        await AskAsync(model, "yang rak R-12 aja");

        Assert.Contains("User: Pesanan rak R-07 minggu lalu mana yang tertunda?\n", model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_letter_is_only_understood_right_after_the_choices()
    {
        await AskAsync(ScriptedChatModel.Rounds(Picked(), Says(Completed)), Message);
        await AskAsync(ScriptedChatModel.Rounds(Picked(), Says("Ada 3.")), "pesanan bulan ini");
        var model = ScriptedChatModel.Rounds(Picked(), Says("Ada 3."));

        await AskAsync(model, "a");

        Assert.NotNull(model.Requests[0].Choice); // the picker, as for any message
        Assert.NotEqual(MessageKind.Choice, LastRun.Kind);
    }

    // --- The text ---

    [Theory]
    [InlineData("a", "A")]
    [InlineData(" B ", "B")]
    [InlineData("b.", "B")]
    [InlineData("A)", "A")]
    [InlineData("yang a", "A")]
    [InlineData("yng b dong", "B")]
    [InlineData("pilih A saja.", "A")]
    [InlineData("opsi b", "B")]
    [InlineData("jawaban a ya", "A")]
    [InlineData("c", null)] // not offered
    [InlineData("a b", null)]
    [InlineData("apa?", null)]
    [InlineData("yang rak A", null)]
    [InlineData("a dan b", null)]
    [InlineData("", null)]
    public void A_choice_is_named_by_its_letter_and_nothing_else(string message, string? letter) =>
        Assert.Equal(letter, AskedBack.Chosen(AskedBack.Choices("satu?", "dua?"), message)?.Letter);

    [Fact]
    public void A_question_is_written_on_one_line_with_a_capital() =>
        Assert.Equal(["Pesanan rak R-07 mana yang tertunda?"], AskedBack.Choices("pesanan rak R-07\n  mana yang tertunda?").Select(choice => choice.Question));

    [Fact]
    public void There_are_at_most_three_choices() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AskedBack.Choices("satu", "dua", "tiga", "empat"));

    private RewriteRun LastRun => _log!.Runs[^1];

    // Records compare their lists by reference.
    private static bool SameRun(RewriteRun expected, RewriteRun actual) =>
        (expected.Kind, expected.Outcome, expected.AskedBack) == (actual.Kind, actual.Outcome, actual.AskedBack) && expected.Problems.SequenceEqual(actual.Problems);

    private static IReadOnlyList<ChatStreamUpdate> Picked() => Says("""{"sumber": "pesanan"}""");

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    private async Task<List<ReplyUpdate>> AskAsync(ScriptedChatModel model, string message)
    {
        var words = new ConnectorQuestionWords(["pesanan"]) { Fields = ["rak"], NeedsPeriod = true };
        var turns = new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            KnowledgeSender.Empty(),
            AttendanceTools.Empty(_clock),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = "Kamu asisten." },
            _clock,
            new MadeUpSource(Orders.Value, "Pesanan", toolbox: _tools, questions: new ConnectorQuestions(words)));
        _log = turns.Rewrites;
        var updates = new List<ReplyUpdate>();
        await foreach (var update in (await turns.StartAsync(new SendChatMessageCommand(_conversation.Id, message, null, SourceId.Auto), Ct)).Reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
