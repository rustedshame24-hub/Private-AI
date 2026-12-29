using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// A follow-up is rewritten the same way for every answer source with tools: the chat brings the frame of the
/// instructions and asks the model, and the toolbox brings what the chat is about and says what a rewrite got wrong
/// (design R2b, section 7). Here the toolbox is one the application has never heard of.
/// </summary>
public sealed class FollowUpRewriteTests
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";
    private const string ToolName = "cek_cuaca";
    private const string Earlier = "bagaimana cuaca Garut besok?";
    private const string FollowUp = "kalau lusa?";

    private static readonly GenerationStats Stats = new(300, 20, TimeSpan.FromSeconds(1));
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private RecordingRewriteLog? _rewrites;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_toolbox_without_rules_of_its_own_gets_the_rules_and_examples_that_fit_any_data()
    {
        var model = ScriptedChatModel.Rounds(Says("bagaimana cuaca Garut lusa?"), Says("Hujan."));

        await AskAsync(model, new StubToolbox(ToolName, "lusa hujan"));

        var instructions = model.Requests[0].Messages[0].Content;
        Assert.StartsWith(
            "You rewrite the user's last message in a chat about the weather so that it can be understood without the conversation.\n- ",
            instructions,
            StringComparison.Ordinal);
        Assert.Contains("\n- If it is not about weather, for example thanks or a greeting, return it unchanged.\n", instructions, StringComparison.Ordinal);
        Assert.Contains("\nExamples (earlier message / last message -> rewritten):\n- \"", instructions, StringComparison.Ordinal);

        // No word of a source that is built in: the rules are for a system nobody has seen yet.
        Assert.DoesNotContain("attendance", instructions, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("employee", instructions, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("absensi", instructions, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("karyawan", instructions, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task What_a_toolbox_brings_goes_between_the_lines_every_rewrite_has()
    {
        var tools = new StubToolbox(ToolName, "lusa hujan")
        {
            FollowUp = new FollowUpGuide("the weather in a city", "weather")
            {
                Rules = ["If the last message names no city, add the city of the earlier messages."],
                Examples = ["\"cuaca Sabang hari ini\" / \"kalau besok?\" -> \"cuaca Sabang besok\""],
            },
        };
        var model = ScriptedChatModel.Rounds(Says("bagaimana cuaca Garut lusa?"), Says("Hujan."));

        await AskAsync(model, tools);

        Assert.Equal(
            """
            You rewrite the user's last message in a chat about the weather in a city so that it can be understood without the conversation.
            - If the last message names no city, add the city of the earlier messages.
            - If it is not about weather, for example thanks or a greeting, return it unchanged.
            - Keep the user's language and words. Do not answer it, and add nothing else.
            Reply with the rewritten message only.
            Examples (earlier message / last message -> rewritten):
            - "cuaca Sabang hari ini" / "kalau besok?" -> "cuaca Sabang besok"
            """.ReplaceLineEndings("\n"),
            model.Requests[0].Messages[0].Content);
    }

    [Fact]
    public async Task The_toolbox_is_asked_about_the_rewrite_with_the_message_the_earlier_question_and_today()
    {
        var tools = new StubToolbox(ToolName, "lusa hujan");
        var model = ScriptedChatModel.Rounds(Says("bagaimana cuaca Garut lusa?"), Says("Hujan."));

        await AskAsync(model, tools);

        Assert.Equal(new FollowUpRewrite(FollowUp, "bagaimana cuaca Garut lusa?", Earlier, new DateOnly(2026, 12, 26)), Assert.Single(tools.Rewrites));
        Assert.Equal("bagaimana cuaca Garut lusa?", model.Requests[1].Messages[^1].Content);
    }

    [Fact]
    public async Task A_rewrite_the_toolbox_refuses_is_asked_for_once_more_with_what_is_wrong()
    {
        // Using the message as written instead loses everything the earlier question said.
        var tools = new StubToolbox(ToolName, "lusa hujan");
        tools.Refuses["bagaimana cuaca Garut besok?"] = ["it lost \"lusa\" of the last message", "it names a period nobody wrote"];
        var model = ScriptedChatModel.Rounds(Says("bagaimana cuaca Garut besok?"), Says("bagaimana cuaca Garut lusa?"), Says("Hujan."));

        var updates = await AskAsync(model, tools);

        Assert.Equal(3, model.Requests.Count);
        var (first, again) = (model.Requests[0], model.Requests[1]);
        Assert.Null(again.Tools);
        Assert.Equal(first.Messages, again.Messages.Take(2));
        Assert.Equal(new ChatTurn(ChatRole.Assistant, "bagaimana cuaca Garut besok?"), again.Messages[2]);
        var correction = again.Messages[3];
        Assert.Equal(ChatRole.User, correction.Role);
        Assert.Contains("it lost \"lusa\" of the last message; it names a period nobody wrote.", correction.Content, StringComparison.Ordinal);
        Assert.EndsWith("Reply with the rewritten message only.", correction.Content, StringComparison.Ordinal);

        // The second rewrite is checked like the first, and used; neither is shown, and both are paid for.
        Assert.Equal(["bagaimana cuaca Garut besok?", "bagaimana cuaca Garut lusa?"], tools.Rewrites.Select(rewrite => rewrite.Rewritten));
        Assert.Equal("bagaimana cuaca Garut lusa?", model.Requests[2].Messages[^1].Content);
        Assert.Equal(["Hujan."], updates.OfType<ReplyText>().Select(text => text.Text));
        Assert.Equal(900, _conversations.Conversations.Single().Messages[^1].Stats!.PromptTokens);

        // For the log, without the words of the question.
        Assert.Equal("FollowUp: UsedAfterRefusal [LostWords]", Logged);
    }

    [Fact]
    public async Task A_rewrite_that_is_wrong_twice_is_not_used_and_not_asked_for_a_third_time()
    {
        var tools = new StubToolbox(ToolName, "lusa hujan");
        tools.Refuses["cuaca Garut besok"] = ["it lost \"lusa\" of the last message"];
        tools.Refuses["cuaca besok di Garut"] = ["it lost \"lusa\" of the last message"];
        var model = ScriptedChatModel.Rounds(Says("cuaca Garut besok"), Says("cuaca besok di Garut"), Says("Hujan."));

        await AskAsync(model, tools);

        Assert.Equal(3, model.Requests.Count);
        Assert.Equal(FollowUp, model.Requests[2].Messages[^1].Content);
        Assert.Equal("FollowUp: RefusedTwice [LostWords]", Logged);
    }

    [Theory]
    [InlineData("")]
    [InlineData("TOO_LONG")]
    public async Task A_reply_that_is_no_question_at_all_is_not_asked_for_again(string reply)
    {
        // Nothing can be named that it lost; the message is used as written, as before.
        var tools = new StubToolbox(ToolName, "lusa hujan");
        var model = ScriptedChatModel.Rounds(Says(reply == "TOO_LONG" ? new string('x', 501) : reply), Says("Hujan."));

        await AskAsync(model, tools);

        Assert.Equal(2, model.Requests.Count);
        Assert.Empty(tools.Rewrites);
        Assert.Equal(FollowUp, model.Requests[1].Messages[^1].Content);
        Assert.Equal("FollowUp: None []", Logged);
    }

    [Fact]
    public async Task A_second_reply_that_is_no_question_at_all_leaves_the_message_as_written()
    {
        var tools = new StubToolbox(ToolName, "lusa hujan");
        tools.Refuses["cuaca Garut besok"] = ["it lost \"lusa\" of the last message"];
        var model = ScriptedChatModel.Rounds(Says("cuaca Garut besok"), Says("   "), Says("Hujan."));

        await AskAsync(model, tools);

        Assert.Equal(FollowUp, model.Requests[2].Messages[^1].Content);
        Assert.Equal("FollowUp: RefusedTwice [LostWords]", Logged);
    }

    /// <summary>The source holds it against the earlier question, as the toolbox does against the message.</summary>
    [Fact]
    public async Task A_rewrite_that_lost_what_the_earlier_question_said_is_asked_for_again()
    {
        var model = ScriptedChatModel.Rounds(Says("bikin tabel cuaca"), Says("bikin tabel cuaca Garut besok"), Says("Hujan."));

        await AskAsync(model, new StubToolbox(ToolName, "besok hujan"), "bikin tabel");

        Assert.Contains(
            "it lost \"Garut\" of the earlier message, which still holds; it lost \"besok\" of the earlier message, which still holds.",
            model.Requests[1].Messages[^1].Content,
            StringComparison.Ordinal);
        Assert.Equal("bikin tabel cuaca Garut besok", model.Requests[2].Messages[^1].Content);
        Assert.Equal("FollowUp: UsedAfterRefusal [LostCondition]", Logged);
    }

    /// <summary>By itself the message says nothing of the earlier question at all.</summary>
    [Fact]
    public async Task A_follow_up_that_only_misses_a_condition_twice_is_used_all_the_same()
    {
        var model = ScriptedChatModel.Rounds(Says("bikin tabel cuaca"), Says("bikin tabel cuaca besok"), Says("Hujan."));

        await AskAsync(model, new StubToolbox(ToolName, "besok hujan"), "bikin tabel");

        Assert.Equal("bikin tabel cuaca besok", model.Requests[2].Messages[^1].Content);
        Assert.Equal("FollowUp: UsedAfterRefusal [LostCondition]", Logged);
    }

    [Fact]
    public async Task A_rewrite_that_is_used_at_once_is_logged_without_a_problem()
    {
        await AskAsync(ScriptedChatModel.Rounds(Says("bagaimana cuaca Garut lusa?"), Says("Hujan.")), new StubToolbox(ToolName, "lusa hujan"));

        Assert.Equal("FollowUp: Used []", Logged);
    }

    /// <summary>The one rewrite of the turn, as the log got it.</summary>
    private string Logged => Assert.Single(_rewrites!.Runs) is var run ? $"{run.Kind}: {run.Outcome} [{string.Join(", ", run.Problems)}]" : string.Empty;

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    /// <summary>Asks <paramref name="message"/> after <see cref="Earlier"/> was answered with the toolbox's tool.</summary>
    private async Task<List<ReplyUpdate>> AskAsync(ScriptedChatModel model, StubToolbox tools, string message = FollowUp)
    {
        var conversation = Conversation.Start(Earlier, Now);
        conversation.AddAssistantMessage(
            "Besok cerah.", Model, Stats, Now,
            answerSource: new SourceId("cuaca"));
        _conversations.Seed(conversation);
        var turns = new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            KnowledgeSender.Empty(),
            AttendanceTools.Empty(),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = "Kamu asisten." },
            _clock,
            new MadeUpSource("cuaca", toolbox: tools, questions: new ConnectorQuestions(new ConnectorQuestionWords(["cuaca"]))));
        _rewrites = turns.Rewrites;
        var updates = new List<ReplyUpdate>();
        await foreach (var update in (await turns.StartAsync(new SendChatMessageCommand(conversation.Id, message, null, "cuaca"), Ct)).Reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
