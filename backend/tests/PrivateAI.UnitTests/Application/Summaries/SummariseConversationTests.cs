using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Application.SummariseConversation;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Application.Summaries;

public sealed class SummariseConversationTests
{
    private const string DefaultModel = "llama3.1:8b-instruct-q4_K_M";
    private const string OtherModel = "qwen3:8b";

    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(promptTokens: 1, completionTokens: 1, duration: TimeSpan.FromSeconds(1));

    private static readonly SourceId Attendance = new("attendance");

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly ChatOptions _options = new()
    {
        DefaultModel = DefaultModel,
        AllowedModels = [DefaultModel, OtherModel],
        ModelsWithThinkingOff = [OtherModel],
        SystemPrompt = "Kamu asisten.",
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_messages_become_a_summary_that_is_saved()
    {
        var conversation = Saved(("PC apa untuk AI? Anggaranku 20 juta.", "RTX 4070 Ti."));
        var model = Writing("- PC untuk AI, anggaran 20 juta\n- Disarankan RTX 4070 Ti");

        var outcome = await SummariseAsync(conversation, model);

        Assert.Equal(new ConversationSummarised(conversation.Id, MessageCount: 2, ModelRequests: 1), outcome);
        Assert.Equal("- PC untuk AI, anggaran 20 juta\n- Disarankan RTX 4070 Ti", conversation.Summary!.Facts);
        Assert.Equal((2, DefaultModel, T0.AddHours(1)), (conversation.Summary.MessageCount, conversation.Summary.Model, conversation.Summary.WrittenAt));
        Assert.Equal(1, _conversations.SaveCount);
        var request = Assert.Single(model.Requests);
        Assert.Equal([ChatRole.System, ChatRole.User], request.Messages.Select(message => message.Role));
        Assert.Contains("Messages:\nPengguna: PC apa untuk AI? Anggaranku 20 juta.\nAsisten: RTX 4070 Ti.", request.Messages[1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("otes so far", request.Messages[1].Content, StringComparison.Ordinal);
        Assert.Equal((4096, 0, 350), (request.ContextWindowTokens, request.Temperature, request.MaxReplyTokens));
        Assert.Null(request.Tools);
    }

    /// <summary>A small model that writes them anew loses a detail every time.</summary>
    [Fact]
    public async Task Earlier_facts_stay_word_for_word_and_the_model_only_adds_to_them()
    {
        var conversation = Saved(("PC apa untuk AI?", "RTX 4070 Ti."));
        conversation.SummariseFirst(2, "- PC untuk AI, disarankan RTX 4070 Ti", [], DefaultModel, T0);
        Say(conversation, "Anggaranku 20 juta.", "Cukup.");
        var model = Writing("- Anggaran 20 juta");

        await SummariseAsync(conversation, model);

        var asked = Assert.Single(model.Requests).Messages[1].Content;
        Assert.Contains("Notes so far:\n- PC untuk AI, disarankan RTX 4070 Ti", asked, StringComparison.Ordinal);
        Assert.Contains("only the notes to add", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("PC apa untuk AI?", asked, StringComparison.Ordinal);
        Assert.Equal((4, "- PC untuk AI, disarankan RTX 4070 Ti\n- Anggaran 20 juta"), (conversation.Summary!.MessageCount, conversation.Summary.Facts));
    }

    [Fact]
    public async Task A_fact_that_is_there_already_is_not_added_again()
    {
        var conversation = Saved(("PC apa untuk AI? Anggaranku 20 juta.", "RTX 4070 Ti."));
        conversation.SummariseFirst(2, "- PC untuk AI\n- Anggaran 20 juta", [], DefaultModel, T0);
        Say(conversation, "Aku ambil RTX 4070 Ti.", "Baik.");

        await SummariseAsync(conversation, Writing("- PC untuk AI.\n- Memilih RTX 4070 Ti\n- anggaran: 20 juta"));

        Assert.Equal("- PC untuk AI\n- Anggaran 20 juta\n- Memilih RTX 4070 Ti", conversation.Summary!.Facts);
    }

    /// <summary>Otherwise nothing told later would ever be noted.</summary>
    [Fact]
    public async Task Facts_that_leave_little_room_are_written_anew()
    {
        var conversation = Saved(("PC apa untuk AI?", "RTX 4070 Ti."));
        var earlier = string.Join('\n', Enumerable.Repeat("- Mesin press sering macet sejak ganti oli", 14));
        Assert.InRange(TokenEstimate.Of(earlier), 200, SummaryNotes.MaxTokens);
        conversation.SummariseFirst(2, earlier, [], DefaultModel, T0);
        Say(conversation, "Anggaranku 20 juta.", "Cukup.");
        var model = Writing("- Mesin press macet sejak ganti oli\n- Anggaran 20 juta");

        await SummariseAsync(conversation, model);

        Assert.Contains("write the notes anew", Assert.Single(model.Requests).Messages[1].Content, StringComparison.Ordinal);
        Assert.Equal("- Mesin press macet sejak ganti oli\n- Anggaran 20 juta", conversation.Summary!.Facts);
    }

    /// <summary>Such as the conversations from before there were summaries.</summary>
    [Fact]
    public async Task A_conversation_longer_than_fits_goes_in_parts_that_are_each_saved()
    {
        var conversation = Saved([.. Enumerable.Range(1, 12).Select(number => ($"Aku cerita {number}: {Words(150)}", $"Jawaban {number}: {Words(200)}"))]);
        var model = Writing("- Banyak cerita");

        var outcome = Assert.IsType<ConversationSummarised>(await SummariseAsync(conversation, model));

        Assert.True(model.Requests.Count > 1, "It was expected not to fit at once.");
        Assert.Equal((24, model.Requests.Count), (outcome.MessageCount, outcome.ModelRequests));
        Assert.Equal(model.Requests.Count, _conversations.SaveCount);
        Assert.All(model.Requests, request => Assert.InRange(request.Messages.Sum(message => TokenEstimate.Of(message.Content)), 1, _options.HistoryTokenBudget));
        Assert.All(Enumerable.Range(1, 12), number =>
            Assert.Single(model.Requests, request => request.Messages[1].Content.Contains($"Aku cerita {number}:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_summary_with_a_made_up_number_is_asked_for_again()
    {
        var conversation = Saved(("Anggaranku 20 juta.", "Baik."));
        var model = Writing("- Anggaran 25 juta", "- Anggaran 20 juta");

        var outcome = await SummariseAsync(conversation, model);

        Assert.Equal(new ConversationSummarised(conversation.Id, MessageCount: 2, ModelRequests: 2), outcome);
        Assert.Equal("- Anggaran 20 juta", conversation.Summary!.Facts);
        var again = model.Requests[1].Messages;
        Assert.Equal((ChatRole.Assistant, "- Anggaran 25 juta"), (again[2].Role, again[2].Content));
        Assert.Contains("\"25\" is not in the messages", again[3].Content, StringComparison.Ordinal);
    }

    /// <summary>A wrong summary is worse than none: the model believes it.</summary>
    [Fact]
    public async Task A_summary_refused_twice_leaves_the_conversation_as_it_was()
    {
        var conversation = Saved(("Anggaranku 20 juta.", "Baik."));

        var outcome = await SummariseAsync(conversation, Writing("- Anggaran 25 juta", "- Anggaran 30 juta, mesin X-99"));

        var refused = Assert.IsType<SummaryRefused>(outcome);
        Assert.Equal([SummaryProblemKind.MadeUpNumber], refused.Problems);
        Assert.Null(conversation.Summary);
        Assert.Equal(0, _conversations.SaveCount);
    }

    /// <summary>Loading another model takes longer than summarising, and the next reply needs the first one again.</summary>
    [Theory]
    [InlineData(OtherModel, OtherModel, false)]
    [InlineData("no-longer-allowed:7b", DefaultModel, null)]
    public async Task The_model_of_the_last_reply_writes_it_when_it_may_still_be_used(string last, string expected, bool? think)
    {
        var conversation = Saved();
        Say(conversation, "Halo, aku Budi.", "Halo Budi!", model: last);
        var model = Writing("- Budi menyapa");

        await SummariseAsync(conversation, model);

        Assert.Equal((expected, think), (model.LastRequest!.Model, model.LastRequest.Think));
        Assert.Equal(expected, conversation.Summary!.Model);
    }

    /// <summary>Most conversations are questions about data, and each request would take the model away from a reply.</summary>
    [Fact]
    public async Task Questions_that_tell_nothing_about_the_user_need_no_model()
    {
        var conversation = Saved();
        conversation.AddAssistantMessage("Halo!", DefaultModel, Stats, T0, answerSource: BuiltInSources.Chat);
        conversation.AddUserMessage("siapa yang terlambat?", T0);
        conversation.AddAssistantMessage("Rina.", DefaultModel, Stats, T0, answerSource: Attendance);
        Say(conversation, "Apa itu OEE?");
        var model = Writing("- Apa saja");

        Assert.Equal(new ConversationSummarised(conversation.Id, MessageCount: 6, ModelRequests: 0), await SummariseAsync(conversation, model));

        Assert.Empty(model.Requests);
        Assert.Equal(["Absensi: siapa yang terlambat?", "Apa itu OEE?"], conversation.Summary!.Asked);
        Assert.Equal(("", (string?)null), (conversation.Summary.Facts, conversation.Summary.Model));
    }

    /// <summary>Written anew, they would lose something every time.</summary>
    [Fact]
    public async Task Facts_stay_word_for_word_when_nothing_new_is_told()
    {
        var conversation = Saved(("Aku cari PC untuk AI.", "RTX 4070 Ti."));
        conversation.SummariseFirst(2, "- PC untuk AI", ["Apa itu VRAM?"], DefaultModel, T0);
        Say(conversation, "Apa itu OEE?");
        var model = Writing("- Lain");

        await SummariseAsync(conversation, model);

        Assert.Empty(model.Requests);
        Assert.Equal((4, "- PC untuk AI", DefaultModel), (conversation.Summary!.MessageCount, conversation.Summary.Facts, conversation.Summary.Model));
        Assert.Equal(["Apa itu VRAM?", "Apa itu OEE?"], conversation.Summary.Asked);
    }

    [Fact]
    public async Task Nothing_is_done_for_a_conversation_that_is_gone_or_summarised()
    {
        var conversation = Saved(("Halo", "Halo!"));
        conversation.SummariseFirst(2, "- Menyapa", [], DefaultModel, T0);
        var model = Writing("- Apa saja");

        Assert.Equal(new NothingToSummarise(conversation.Id), await SummariseAsync(conversation, model));
        var gone = Conversation.Start("Halo", T0);
        Assert.Equal(new NothingToSummarise(gone.Id), await SummariseAsync(gone, model));

        Assert.Empty(model.Requests);
    }

    [Fact]
    public async Task A_conversation_deleted_while_it_is_summarised_is_no_error()
    {
        var conversation = Saved(("Aku dari Gudang", "Halo!"));
        _conversations.SaveFailure = new ConversationDeletedException(conversation.Id, new InvalidOperationException());

        Assert.Equal(new NothingToSummarise(conversation.Id), await SummariseAsync(conversation, Writing("- Dari Gudang")));
    }

    // --- When ---

    [Fact]
    public void A_conversation_outgrows_soon_when_a_long_reply_would_leave_no_room_for_the_next_question()
    {
        var conversation = Conversation.Start(Words(300), T0);

        Assert.False(HistoryOutgrows.Soon(conversation, _options));
        while (!HistoryOutgrows.Soon(conversation, _options))
        {
            Say(conversation, Words(100), model: DefaultModel);
        }

        var used = conversation.Messages.Sum(message => TokenEstimate.Of(message.Content));
        Assert.InRange(used, _options.HistoryTokenBudget - _options.ReplyTokenReserve - 250, _options.HistoryTokenBudget - _options.ReplyTokenReserve + 250);

        conversation.SummariseFirst(conversation.Messages.Count, "- Kata", [], DefaultModel, T0);
        Assert.False(HistoryOutgrows.Soon(conversation, _options));
    }

    private async Task<SummariseConversationOutcome> SummariseAsync(Conversation conversation, ScriptedChatModel model) =>
        await new SummariseConversationHandler(
                _conversations,
                _conversations,
                model,
                new AnswerSources([new ChatSource(), new MadeUpSource("attendance", "Absensi")], AnswerSourceSettings.Standard),
                _options,
                new FixedTimeProvider(T0.AddHours(1)))
            .Handle(new SummariseConversationCommand(conversation.Id), Ct);

    private Conversation Saved(params (string Question, string Answer)[] exchanges)
    {
        var conversation = Conversation.Start(exchanges is [var (first, _), ..] ? first : "Halo", T0);
        if (exchanges is [var (_, answer), ..])
        {
            conversation.AddAssistantMessage(answer, DefaultModel, Stats, T0, answerSource: BuiltInSources.Chat);
        }

        foreach (var exchange in exchanges.Skip(1))
        {
            Say(conversation, exchange.Question, exchange.Answer);
        }

        _conversations.Seed(conversation);
        return conversation;
    }

    private static void Say(Conversation conversation, string question, string answer = "Baik.", string model = DefaultModel)
    {
        conversation.AddUserMessage(question, T0);
        conversation.AddAssistantMessage(answer, model, Stats, T0, answerSource: BuiltInSources.Chat);
    }

    private static ScriptedChatModel Writing(params string[] summaries) =>
        ScriptedChatModel.Rounds([.. summaries.Select(text => (IReadOnlyList<ChatStreamUpdate>)[new ChatTextDelta(text), new ChatCompleted(Stats)])]);

    private static string Words(int count) => string.Join(' ', Enumerable.Repeat("kata", count));
}
