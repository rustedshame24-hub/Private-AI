using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// A source the application has never heard of is offered, chosen, answered from and saved by registering it, without
/// a change anywhere else (ADR-0025).
/// </summary>
public sealed class ChatWithMadeUpSourceTests
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";

    private static readonly GenerationStats Stats = new(300, 20, TimeSpan.FromSeconds(1));

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly FixedTimeProvider _clock = new(new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task It_is_offered_chosen_and_answered_from()
    {
        var weather = new MadeUpSource("cuaca", "Cuaca", pickerLine: "Weather station: online");
        var model = ScriptedChatModel.Rounds(Says("""{"sumber": "cuaca"}"""), Says("Cerah."));

        var updates = await AskAsync(model, "bagaimana cuaca besok?", weather);

        var picker = model.Requests[0];
        Assert.Contains("cuaca", picker.Choice!.Values);
        Assert.Contains("\n- cuaca: everything about cuaca\n", picker.Messages[0].Content, StringComparison.Ordinal);
        Assert.Contains("\n- Anything about cuaca is cuaca.\n", picker.Messages[0].Content, StringComparison.Ordinal);
        Assert.Contains("\n- \"cuaca?\" -> cuaca\n", picker.Messages[0].Content, StringComparison.Ordinal);
        Assert.Contains("\nWeather station: online\nMessage: ", picker.Messages[1].Content, StringComparison.Ordinal);
        Assert.Equal(new ReplySourceChosen(new SourceId("cuaca"), AnswerSourceChosenBy.Picker, "Cuaca"), updates[0]);
        Assert.Equal("Weather station: online", weather.Question!.Hint!.PickerLine);
        Assert.Equal("Kamu asisten.\n\nAnswer about cuaca.", model.Requests[1].Messages[0].Content);
        Assert.Equal(new SourceId("cuaca"), _conversations.Conversations.Single().Messages[^1].AnswerSource);
    }

    [Fact]
    public async Task Its_tools_are_offered_and_run()
    {
        var tools = new StubToolbox("cek_cuaca", "besok cerah");
        var call = new ChatToolCallRequested(new("cek_cuaca", new Dictionary<string, string>()));
        var model = ScriptedChatModel.Rounds([call, new ChatCompleted(Stats)], Says("Cerah."));

        await AskAsync(model, "bagaimana cuaca besok?", new MadeUpSource("cuaca", toolbox: tools), source: "cuaca");

        Assert.Equal(["cek_cuaca"], model.Requests[0].Tools!.Select(tool => tool.Name));
        Assert.Single(tools.Calls);
        Assert.Contains("besok cerah", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plain_chat_says_it_can_be_asked()
    {
        var model = ScriptedChatModel.Rounds(Says("""{"sumber": "biasa"}"""), Says("Banyak."));

        await AskAsync(model, "kamu bisa apa?", new MadeUpSource("cuaca", "Cuaca"));

        Assert.Contains("\n- Cuaca: everything about it.\n", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    /// <summary>A source that cannot look must not stop a question for another source; why is reported for the log.</summary>
    [Fact]
    public async Task When_it_cannot_look_at_the_question_the_others_still_answer()
    {
        var failure = new InvalidOperationException("down");
        var model = ScriptedChatModel.Rounds(Says("""{"sumber": "biasa"}"""), Says("Halo!"));

        var updates = await AskAsync(model, "halo", new MadeUpSource("cuaca", failure: failure));

        Assert.Same(failure, Assert.IsType<ReplySourceChosen>(updates[0]).HintFailure);
        Assert.IsType<ReplyFinished>(updates[^1]);
    }

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    private async Task<List<ReplyUpdate>> AskAsync(ScriptedChatModel model, string message, MadeUpSource added, string? source = null)
    {
        var turns = new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            KnowledgeSender.Empty(),
            AttendanceTools.Empty(),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = "Kamu asisten." },
            _clock,
            added);
        var updates = new List<ReplyUpdate>();
        await foreach (var update in (await turns.StartAsync(new SendChatMessageCommand(null, message, null, source), Ct)).Reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
