using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.IndexConversation;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;
using PrivateAI.UnitTests.Application.Notes;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.EarlierConversations;

/// <summary>
/// Whole chat turns about earlier conversations, with the real Chat and Memory modules. A topic is as close as the keyword it
/// shares with the question (<see cref="KeywordEmbedder"/>).
/// </summary>
public sealed class ChatWithEarlierConversationsTests : IDisposable
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";
    private const string Picked = """{"sumber": "percakapan"}""";

    private static readonly DateTimeOffset Now = new(2027, 1, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Then = new(2027, 1, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(300, 20, TimeSpan.FromSeconds(1));
    private static readonly SourceId Attendance = new("attendance");
    private static readonly SourceId Earlier = new("conversations");

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryConversationIndex _index = new();
    private readonly InMemoryNotes _notes = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;

    public ChatWithEarlierConversationsTests()
    {
        var attendance = AttendanceFile.Source(AttendanceTools.Empty());
        _services = new ServiceCollection()
            .AddLogging()
            .AddUseCasePipeline()
            .AddSingleton<IConversationReadOnlyRepository>(_conversations)
            .AddSingleton<IConversationIndex>(_index)
            .AddSingleton<IMemoryReadOnlyRepository>(_notes)
            .AddSingleton<ITextEmbedder>(new KeywordEmbedder())
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton(new MemoryOptions())
            .AddSingleton(new AnswerSources([new ChatSource(), attendance], AnswerSourceSettings.Standard))
            .AddScoped<ConversationSearch>()
            .AddScoped<EarlierConversationsSource>()
            .BuildServiceProvider();
        _scope = _services.CreateScope();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EarlierConversationsSource Source => _scope.ServiceProvider.GetRequiredService<EarlierConversationsSource>();

    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
    }

    /// <summary>One switch for everything that is remembered (design R5, section 7).</summary>
    [Fact]
    public async Task With_the_memory_turned_off_nothing_is_looked_for()
    {
        await SaidAsync(("Rencanaku cuti ke Bali", "Ambil cuti minggu kedua, karena tiketnya 900 ribu.", BuiltInSources.Chat));
        _notes.Add(MemorySettings.Of(TestUser.BuiltIn, isOn: false, Now));
        var model = ScriptedChatModel.Rounds(Says("Kusarankan minggu kedua [1]."));

        var updates = await AskAsync(model, "kemarin kita bahas cuti, saranmu apa?", source: Earlier.Value);

        Assert.Empty(model.Requests);
        Assert.Empty(Assert.Single(updates.OfType<ReplyConversationsFound>()).Conversations);
        Assert.Equal("Ingatan sedang dimatikan, jadi percakapan lama tidak dicari. Nyalakan di halaman Ingatan.", updates.OfType<ReplyFinished>().Single().AssistantMessage.Content);
    }

    [Fact]
    public async Task It_is_answered_from_what_was_said_then_with_the_conversation_as_its_reference()
    {
        var earlier = await SaidAsync(("Rencanaku cuti ke Bali", "Ambil cuti minggu kedua, karena tiketnya 900 ribu.", BuiltInSources.Chat));
        await SaidAsync(("sandi wifi apa?", "Tanya IT.", BuiltInSources.Chat));
        var model = ScriptedChatModel.Rounds(Says("Kusarankan minggu kedua [1]."));

        var updates = await AskAsync(model, "dulu kita bahas cuti, saranmu apa?");

        EarlierConversation[] references = [new(1, earlier.Id, "Rencanaku cuti ke Bali", Then)];
        Assert.Equal(new ReplySourceChosen(Earlier, AnswerSourceChosenBy.Conversation, "Percakapan lama"), updates[0]);
        Assert.Equal(references, Assert.IsType<ReplyConversationsFound>(updates[1]).Conversations);
        var request = Assert.Single(model.Requests);
        Assert.EndsWith(
            """
            <excerpts>
            [1] 3 Januari 2027, "Rencanaku cuti ke Bali"
            User: Rencanaku cuti ke Bali
            You: Ambil cuti minggu kedua, karena tiketnya 900 ribu.
            </excerpts>
            """.ReplaceLineEndings("\n"),
            request.Messages[0].Content,
            StringComparison.Ordinal);
        Assert.Equal("dulu kita bahas cuti, saranmu apa?", request.Messages[^1].Content);

        var saved = Saved(updates);
        Assert.Equal(references, saved.EarlierConversations);
        Assert.Equal(Earlier, saved.AnswerSource);
        Assert.Null(saved.Sources);
        Assert.Empty(saved.Check!.Numbers);
    }

    /// <summary>So what the picker is asked about any other message, and how well it chooses, is as it was measured.</summary>
    [Theory]
    [InlineData("berapa hari cuti tahunan?", false)]
    [InlineData("siapa yang cuti kemarin?", false)]
    [InlineData("rencana cuti yang dulu kita susun gimana?", true)]
    public async Task The_picker_is_only_told_about_it_when_the_message_may_refer_to_a_conversation(string message, bool isOffered)
    {
        var model = ScriptedChatModel.Rounds(Says("""{"sumber": "biasa"}"""), Says("Baik."));

        await AskAsync(model, message);

        Assert.Equal(isOffered, model.Requests[0].Choice!.Values.Contains("percakapan"));
        Assert.Equal(isOffered, model.Requests[0].Messages[0].Content.Contains("percakapan", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_picker_may_choose_it_when_the_words_cannot_tell()
    {
        var earlier = await SaidAsync(("Rencanaku cuti ke Bali", "Ambil minggu kedua.", BuiltInSources.Chat));

        var updates = await AskAsync(ScriptedChatModel.Rounds(Says(Picked), Says("Minggu kedua [1].")), "rencana cuti yang dulu kita susun gimana?");

        Assert.Equal(new ReplySourceChosen(Earlier, AnswerSourceChosenBy.Picker, "Percakapan lama"), updates[0]);
        Assert.Equal([earlier.Id], Saved(updates).EarlierConversations!.Select(conversation => conversation.ConversationId));
    }

    [Fact]
    public async Task What_was_never_talked_about_is_said_without_the_model()
    {
        await SaidAsync(("sandi wifi apa?", "Tanya IT.", BuiltInSources.Chat));
        var model = ScriptedChatModel.Rounds(Says("Tidak terpakai."));

        var updates = await AskAsync(model, "dulu kita bahas cuti, saranmu apa?");

        Assert.Empty(model.Requests);
        Assert.Empty(Assert.IsType<ReplyConversationsFound>(updates[1]).Conversations);
        Assert.StartsWith("Percakapan tentang itu tidak ditemukan.", Saved(updates).Content, StringComparison.Ordinal);
        Assert.Equal(AnswerOutcome.NotFound, Trace().Outcome);
    }

    /// <summary>The numbers go out of date, and who may see them can change.</summary>
    [Fact]
    public async Task What_a_system_answered_is_not_said_again()
    {
        var earlier = await SaidAsync(("siapa yang cuti minggu ini?", "Rina Wijaya, 3 hari.", Attendance));
        var model = ScriptedChatModel.Rounds(Says("Tidak terpakai."));

        var updates = await AskAsync(model, "kemarin kita bahas cuti, siapa itu?");

        Assert.Empty(model.Requests);
        var saved = Saved(updates);
        Assert.Equal(
            """
            Itu pernah ditanyakan:

            - 3 Januari 2027, ke Absensi: "siapa yang cuti minggu ini?" [1]

            Jawabannya tidak diambil dari percakapan lama, karena datanya bisa sudah berubah. Tanyakan lagi untuk data terbaru.
            """.ReplaceLineEndings("\n"),
            saved.Content);
        Assert.Equal([new EarlierConversation(1, earlier.Id, "siapa yang cuti minggu ini?", Then)], saved.EarlierConversations);
        Assert.Equal(AnswerOutcome.Answered, Trace().Outcome);
    }

    [Fact]
    public async Task Next_to_what_was_said_the_model_only_reads_that_a_system_answered()
    {
        await SaidAsync(
            ("siapa yang cuti minggu ini?", "Rina Wijaya, 3 hari.", Attendance),
            ("cara mengatur cuti biar tidak bentrok?", "Buat jadwal bergilir.", BuiltInSources.Chat));
        var model = ScriptedChatModel.Rounds(Says("Jadwal bergilir [1]."));

        await AskAsync(model, "kemarin kita bahas cuti, saranmu apa?");

        var prompt = Assert.Single(model.Requests).Messages[0].Content;
        Assert.Contains("User: siapa yang cuti minggu ini?\n(This was answered from Absensi.", prompt, StringComparison.Ordinal);
        Assert.Contains("You: Buat jadwal bergilir.", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Rina", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_topic_the_latest_conversations_are_listed_but_not_the_one_it_is_asked_in()
    {
        var older = await SaidAsync(("apa itu lembur?", "Kerja tambahan.", BuiltInSources.Chat));

        var updates = await AskAsync(ScriptedChatModel.Rounds(Says("Tidak terpakai.")), "kemarin kita bahas apa aja?");

        Assert.Equal("Ini percakapan terakhir Anda:\n\n- 3 Januari 2027: apa itu lembur? [1]", Saved(updates).Content);
        Assert.Equal([older.Id], Saved(updates).EarlierConversations!.Select(conversation => conversation.ConversationId));
    }

    [Fact]
    public async Task Without_a_topic_and_without_other_conversations_it_says_so()
    {
        var updates = await AskAsync(ScriptedChatModel.Rounds(Says("Tidak terpakai.")), "kemarin kita bahas apa aja?");

        Assert.Equal("Belum ada percakapan lain.", Saved(updates).Content);
        Assert.Equal(AnswerOutcome.NotFound, Trace().Outcome);
    }

    /// <summary>It is still in the index until the worker removes it.</summary>
    [Fact]
    public async Task A_conversation_that_was_just_deleted_is_not_found()
    {
        var deleted = await SaidAsync(("Rencanaku cuti ke Bali", "Baik.", BuiltInSources.Chat));
        await _conversations.DeleteAsync(deleted.Id, Ct);

        var updates = await AskAsync(ScriptedChatModel.Rounds(Says("Tidak terpakai.")), "dulu kita bahas cuti, saranmu apa?");

        Assert.Empty(Saved(updates).EarlierConversations!);
    }

    /// <summary>A conversation may go on for days. What was said in it is above the question, so there is nothing to refer to.</summary>
    [Fact]
    public async Task What_was_said_in_the_same_conversation_is_answered_from_the_messages_above()
    {
        var current = await SaidAsync(("Rencanaku cuti ke Bali", "Baik.", BuiltInSources.Chat));
        var model = ScriptedChatModel.Rounds(Says("Ke Bali."));

        var updates = await AskAsync(model, "kemarin kita bahas cuti, rencanaku ke mana?", current.Id);

        var request = Assert.Single(model.Requests);
        Assert.Contains("said earlier in this same conversation", request.Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal("Rencanaku cuti ke Bali", request.Messages[1].Content);
        Assert.Equal("Ke Bali.", Saved(updates).Content);
        Assert.Empty(Saved(updates).EarlierConversations!);
    }

    /// <summary>The user starts about it again in a new conversation, and then remembers the earlier one.</summary>
    [Fact]
    public async Task Another_conversation_about_the_same_is_found_all_the_same()
    {
        var earlier = await SaidAsync(("Rencanaku cuti ke Bali", "Ambil minggu kedua.", BuiltInSources.Chat));
        var current = await SaidAsync(("Aku mau cuti lagi", "Baik.", BuiltInSources.Chat));

        var updates = await AskAsync(ScriptedChatModel.Rounds(Says("Bali [1].")), "dulu kita bahas cuti, rencanaku ke mana?", current.Id);

        Assert.Equal([earlier.Id], Saved(updates).EarlierConversations!.Select(conversation => conversation.ConversationId));
    }

    /// <summary>It says nothing by itself: it is looked for, and asked, together with the question before it.</summary>
    [Theory]
    [InlineData("tujuannya ke mana?")]
    [InlineData("waktu itu tujuannya ke mana?")]
    public async Task A_follow_up_stays_with_the_earlier_conversations(string message)
    {
        await SaidAsync(("Rencanaku cuti ke Bali", "Ambil minggu kedua.", BuiltInSources.Chat));
        var first = await AskAsync(ScriptedChatModel.Rounds(Says("Minggu kedua [1].")), "dulu kita bahas cuti, saranmu apa?");
        var model = ScriptedChatModel.Rounds(Says("Bali [1]."));

        var updates = await AskAsync(model, message, ConversationOf(first));

        Assert.Equal(new ReplySourceChosen(Earlier, AnswerSourceChosenBy.Conversation, "Percakapan lama"), updates[0]);
        Assert.Equal(
            $"dulu kita bahas cuti, saranmu apa? {message}\n\n(Answer only the last question: \"{message}\")",
            Assert.Single(model.Requests).Messages[^1].Content);
        Assert.Single(Saved(updates).EarlierConversations!);
    }

    /// <summary>"Waktu itu" also points back at the question before it, which was about something else.</summary>
    [Fact]
    public async Task A_message_that_refers_to_a_conversation_does_not_stay_with_another_source()
    {
        var current = await SaidAsync(("siapa yang terlambat?", "Rina.", Attendance));

        var updates = await AskAsync(ScriptedChatModel.Rounds(Says("Tidak terpakai.")), "yang kita bahas waktu itu soal cuti apa?", current.Id);

        Assert.Equal(Earlier, Assert.IsType<ReplySourceChosen>(updates[0]).Source);
    }

    [Fact]
    public async Task A_number_that_was_not_said_then_is_pointed_out()
    {
        await SaidAsync(("Rencanaku cuti ke Bali", "Tiketnya 900 ribu.", BuiltInSources.Chat));

        var updates = await AskAsync(ScriptedChatModel.Rounds(Says("Tiketnya 950 ribu [1].")), "dulu kita bahas cuti, tiketnya berapa?");

        Assert.Equal(["950"], Saved(updates).Check!.Numbers);
        Assert.Contains(AnswerProblem.NeedsCheck, Trace().Problems);
    }

    /// <summary>Four long conversations: three at most, and together no more than their share of the context window.</summary>
    [Fact]
    public async Task What_the_model_reads_of_them_has_a_limit()
    {
        var answer = string.Concat(Enumerable.Repeat("Ambil cuti di minggu kedua bulan depan. ", 60));
        for (var number = 1; number <= 4; number++)
        {
            await SaidAsync(($"Rencana cuti {number}", answer, BuiltInSources.Chat));
        }

        var model = ScriptedChatModel.Rounds(Says("Minggu kedua [1]."));
        var updates = await AskAsync(model, "dulu kita bahas cuti, saranmu apa?");

        var prompt = Assert.Single(model.Requests).Messages[0].Content;
        var excerpts = prompt[prompt.IndexOf("<excerpts>", StringComparison.Ordinal)..];
        Assert.InRange(TokenEstimate.Of(excerpts), 600, 1020);
        Assert.Equal(2, Saved(updates).EarlierConversations!.Count);
        Assert.Contains('…', excerpts);
    }

    /// <summary>A pasted text may say "kemarin kita bahas" and is no question about it. Chosen by hand, there is no room for both.</summary>
    [Fact]
    public async Task A_message_that_leaves_no_room_is_answered_without_the_model()
    {
        await SaidAsync(("Rencanaku cuti ke Bali", "Baik.", BuiltInSources.Chat));
        var message = $"kemarin kita bahas cuti {string.Concat(Enumerable.Repeat("dan seterusnya ", 500))}";
        var offered = ScriptedChatModel.Rounds(Says("""{"sumber": "biasa"}"""), Says("Baik."));
        await AskAsync(offered, message);
        var byHand = ScriptedChatModel.Rounds(Says("Baik."));

        var updates = await AskAsync(byHand, message, source: "conversations");

        Assert.DoesNotContain("percakapan", offered.Requests[0].Choice!.Values);
        Assert.Empty(byHand.Requests);
        Assert.StartsWith("Pesannya terlalu panjang", Saved(updates).Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_the_index_is_down_the_question_ends_with_that()
    {
        _index.Failure = new SearchIndexException(SearchIndexError.Unavailable, "down");

        await Assert.ThrowsAsync<SearchIndexException>(() => AskAsync(ScriptedChatModel.Rounds(Says("Tidak terpakai.")), "dulu kita bahas cuti, saranmu apa?"));

        Assert.Equal((AnswerOutcome.Failed, "KnowledgeIndexUnavailable"), (Trace().Outcome, Trace().Failure));
    }

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    private static Message Saved(List<ReplyUpdate> updates) => Assert.IsType<ReplyFinished>(updates[^1]).AssistantMessage;

    private static Guid ConversationOf(List<ReplyUpdate> updates) => Saved(updates).ConversationId;

    /// <summary>How the last question was answered.</summary>
    private AnswerTrace Trace() =>
        _conversations.Conversations.SelectMany(conversation => conversation.Messages).Select(message => message.Trace).OfType<AnswerTrace>().Last();

    /// <summary>A conversation of two weeks ago, which can be found.</summary>
    private async Task<Conversation> SaidAsync(params (string Question, string Answer, SourceId Source)[] exchanges)
    {
        var conversation = Conversation.Start(exchanges[0].Question, Then);
        for (var index = 0; index < exchanges.Length; index++)
        {
            if (index > 0)
            {
                conversation.AddUserMessage(exchanges[index].Question, Then);
            }

            conversation.AddAssistantMessage(exchanges[index].Answer, Model, Stats, Then, answerSource: exchanges[index].Source);
        }

        _conversations.Seed(conversation);
        await _scope.ServiceProvider.GetRequiredService<ISender>().Send(new IndexConversationCommand(conversation.Id), Ct);
        return conversation;
    }

    private async Task<List<ReplyUpdate>> AskAsync(ScriptedChatModel model, string message, Guid? conversation = null, string? source = null)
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
            Source);
        var updates = new List<ReplyUpdate>();
        await foreach (var update in (await turns.StartAsync(new SendChatMessageCommand(conversation, message, null, source), Ct)).Reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
