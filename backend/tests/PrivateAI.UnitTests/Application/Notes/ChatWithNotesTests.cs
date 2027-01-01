using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.AskQuestion;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Notes;

/// <summary>
/// Whole chat turns with what the user wants to be remembered, with the real Chat and Memory modules. A note matters for a question
/// when they share a keyword (<see cref="KeywordEmbedder"/>).
/// </summary>
public sealed class ChatWithNotesTests : IDisposable
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";
    private const string SystemPrompt = "Kamu asisten.";

    private static readonly DateTimeOffset Now = new(2027, 1, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(300, 20, TimeSpan.FromSeconds(1));

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryKnowledgeDocumentRepository _documents = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly InMemoryNotes _notes = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private readonly ScriptedChatModel _model = ScriptedChatModel.Replying(Stats, "Baik.");
    private readonly List<ServiceProvider> _services = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _services.ForEach(services => services.Dispose());

    [Fact]
    public async Task The_model_reads_the_notes_that_matter_with_their_day_and_the_reply_keeps_which()
    {
        var singkat = Remembered("jawab singkat saja", NoteKind.Preference, daysAgo: 1);
        var cuti = Remembered("cuti tahunanku sisa 3 hari", daysAgo: 5);
        Remembered("sandi pintu gudang diganti Pak Budi", daysAgo: 3);

        var updates = await AskAsync("ide liburan buat cuti dong");

        var request = Assert.Single(_model.Requests);
        var system = request.Messages[0].Content;
        Assert.Equal("ide liburan buat cuti dong\n\n(Untuk setiap jawaban: jawab singkat saja)", request.Messages[^1].Content);
        Assert.Equal("ide liburan buat cuti dong", Conversation.Messages[0].Content);
        Assert.StartsWith($"{SystemPrompt}\n\n", system, StringComparison.Ordinal);
        Assert.EndsWith(
            """
            <notes>
            - 15 Januari 2027: "cuti tahunanku sisa 3 hari"
            </notes>
            """.ReplaceLineEndings("\n"),
            system,
            StringComparison.Ordinal);
        Assert.DoesNotContain("excerpt", system, StringComparison.Ordinal);
        Assert.Equal([cuti.Id, singkat.Id], Assert.Single(updates.OfType<ReplyNotesUsed>()).Notes.Read);
        Assert.Equal([cuti.Id, singkat.Id], Saved().Notes!.Read);
    }

    /// <summary>So nothing changes for whoever has no notes, and for questions they do not matter for.</summary>
    [Fact]
    public async Task Without_a_note_that_matters_the_request_is_as_it_was()
    {
        await AskAsync("ide liburan buat cuti dong");
        Remembered("sandi pintu gudang diganti Pak Budi");
        var updates = await AskAsync("ide liburan buat cuti dong");

        Assert.Equal(_model.Requests[0].Messages, _model.Requests[1].Messages);
        Assert.Empty(updates.OfType<ReplyNotesUsed>());
        Assert.Null(Saved().Notes);
    }

    [Theory]
    [InlineData("cuti tahunanku sisa 3 hari", "cuti tahunanku sisa 3 hari")]
    [InlineData("jawab singkat saja", "jawab singkat saja")]
    public async Task Turned_off_over_or_deleted_it_is_not_read(string text, string _)
    {
        var kind = text.StartsWith("jawab", StringComparison.Ordinal) ? NoteKind.Preference : NoteKind.Context;
        Remembered(text, kind, validUntil: new DateOnly(2027, 1, 19));
        await AskAsync("ide liburan buat cuti dong");
        var note = Remembered(text, kind);
        _notes.Add(MemorySettings.Of(TestUser.BuiltIn, isOn: false, Now));
        await AskAsync("ide liburan buat cuti dong");
        _notes.Settings!.Turn(isOn: true, Now);
        await AskAsync("ide liburan buat cuti dong");
        await _notes.DeleteAsync(note.Id, Ct);
        await AskAsync("ide liburan buat cuti dong");

        Assert.Equal([false, false, true, false], _model.Requests.Select(request => Sent(request).Contains(text, StringComparison.Ordinal)));
    }

    /// <summary>The older one is closer to the question, and wrong by now.</summary>
    [Fact]
    public async Task A_note_does_not_come_without_a_later_one_about_the_same()
    {
        var options = new MemoryOptions { MinNoteScore = 0.9, MinSameScore = 0.6 };
        var first = Remembered("cuti aku ambil Juli", daysAgo: 9);
        var later = Remembered("cuti jadi Agustus karena lembur", daysAgo: 2);

        var updates = await AskAsync("ide liburan buat cuti dong", options: options);

        Assert.Equal([first.Id, later.Id], Assert.Single(updates.OfType<ReplyNotesUsed>()).Notes.Read);
    }

    [Fact]
    public async Task There_are_never_more_than_a_small_model_can_use()
    {
        for (var day = 9; day > 0; day--)
        {
            Remembered($"jawab dengan cara {day}", NoteKind.Preference, daysAgo: day);
            Remembered($"cuti nomor {day}", daysAgo: day);
        }

        await AskAsync("ide liburan buat cuti dong");

        Assert.EndsWith("(Untuk setiap jawaban: jawab dengan cara 3; jawab dengan cara 2; jawab dengan cara 1)", _model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
        Assert.Equal(2, Count(_model.Requests[0].Messages[0].Content, "cuti nomor"));
    }

    [Fact]
    public async Task A_follow_up_is_about_the_question_before_it_too()
    {
        Remembered("cuti tahunanku sisa 3 hari");
        await AskAsync("ide liburan buat cuti dong");
        var conversation = _conversations.Conversations.Single().Id;
        await AskAsync("kalau yang lebih murah?", conversation: conversation);

        Assert.Contains("cuti tahunanku sisa 3 hari", _model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    /// <summary>A greeting is about nothing, and would otherwise get whatever note is closest.</summary>
    [Fact]
    public async Task A_greeting_only_gets_how_to_answer()
    {
        Remembered("cuti tahunanku sisa 3 hari");
        Remembered("panggil aku Ardi", NoteKind.Preference);

        await AskAsync("halo", options: new MemoryOptions { MinNoteScore = 0 });

        Assert.Equal("halo\n\n(Untuk setiap jawaban: panggil aku Ardi)", _model.Requests[0].Messages[^1].Content);
        Assert.DoesNotContain("<notes>", _model.Requests[0].Messages[0].Content, StringComparison.Ordinal);
    }

    /// <summary>"Aku di bagian Gudang" would filter data that nobody asked to filter.</summary>
    [Fact]
    public async Task A_source_of_data_does_not_read_them()
    {
        Remembered("jawab singkat saja", NoteKind.Preference);
        Remembered("cuti tahunanku sisa 3 hari");

        var updates = await AskAsync("siapa yang cuti kemarin?", source: "attendance");

        Assert.All(_model.Requests, AssertHasNoNotes);
        Assert.Empty(updates.OfType<ReplyNotesUsed>());
    }

    [Fact]
    public async Task Next_to_passages_the_passages_are_right_and_a_number_from_a_note_is_not_made_up()
    {
        Remembered("cuti tahunanku sisa 3 hari");
        PassageSaying("Karyawan mendapat 12 hari cuti tahunan.");
        var model = ScriptedChatModel.Replying(Stats, "Jatahnya 12 hari [1], dan sisamu 3 hari. Jadi 9 hari.");

        await AskAsync("jatah cuti tahunan berapa, dan sisaku?", source: "documents", model: model);

        var system = Assert.Single(model.Requests).Messages[0].Content;
        Assert.Contains("When a note and an excerpt disagree, the excerpt is right", system, StringComparison.Ordinal);
        Assert.True(system.IndexOf("</excerpts>", StringComparison.Ordinal) < system.IndexOf("<notes>", StringComparison.Ordinal));
        Assert.Equal(["9"], Saved().Check!.Numbers);
        Assert.Single(Saved().Notes!.Read);
    }

    /// <summary>The application says it, and no note changes that.</summary>
    [Fact]
    public async Task A_question_no_document_answers_has_nothing_to_do_with_them()
    {
        Remembered("cuti tahunanku sisa 3 hari");

        var updates = await AskAsync("aturan cuti?", source: "documents");

        Assert.Empty(_model.Requests);
        Assert.Empty(updates.OfType<ReplyNotesUsed>());
        Assert.Null(Saved().Notes);
    }

    /// <summary>The reply does not need them, so it is written all the same.</summary>
    [Fact]
    public async Task Without_the_embedding_model_the_notes_on_how_to_answer_are_still_read()
    {
        var failure = new EmbeddingModelException(EmbeddingModelError.Unavailable, "down");
        Remembered("cuti tahunanku sisa 3 hari");
        var updates = await AskAsync("ide liburan buat cuti dong", embedder: KeywordEmbedder.Failing(failure));
        var singkat = Remembered("jawab singkat saja", NoteKind.Preference);
        var again = await AskAsync("ide liburan buat cuti dong", embedder: KeywordEmbedder.Failing(failure));

        Assert.Equal(new ReplyNotesUsed(new NotesOfReply([]), failure), Assert.Single(updates.OfType<ReplyNotesUsed>()));
        Assert.Equal(new ReplyNotesUsed(new NotesOfReply([singkat.Id]), failure), Assert.Single(again.OfType<ReplyNotesUsed>()));
        Assert.DoesNotContain("<notes>", _model.Requests[0].Messages[0].Content, StringComparison.Ordinal);
        Assert.Contains("jawab singkat saja", _model.Requests[1].Messages[^1].Content, StringComparison.Ordinal);
    }

    /// <summary>Two evaluations must differ because of what was changed between them.</summary>
    [Fact]
    public async Task A_question_that_is_only_tried_is_answered_without_them()
    {
        Remembered("jawab singkat saja", NoteKind.Preference);
        var turns = Turns(_model, null, null);
        var handler = new AskQuestionHandler(
            new ReplySender(turns), TestUser.BuiltIn, new ChatOptions { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = SystemPrompt }, _clock);

        await handler.Handle(new AskQuestionQuery("apa itu 5S?", null), Ct);

        Assert.All(_model.Requests, AssertHasNoNotes);
    }

    /// <summary>It is the last thing the model reads, also when the message is sent together with the question before it.</summary>
    [Fact]
    public async Task How_to_answer_comes_after_what_a_follow_up_is_searched_and_asked_as()
    {
        Remembered("jawab singkat saja", NoteKind.Preference);
        PassageSaying("Karyawan mendapat 12 hari cuti tahunan.");
        await AskAsync("jatah cuti tahunan berapa?", source: "documents");

        await AskAsync("kalau karyawan kontrak?", source: "documents", conversation: Conversation.Id);

        var asked = _model.Requests[1].Messages[^1].Content;
        Assert.Contains("jatah cuti tahunan berapa?", asked, StringComparison.Ordinal);
        Assert.EndsWith("kalau karyawan kontrak?\n\n(Untuk setiap jawaban: jawab singkat saja)", asked, StringComparison.Ordinal);
    }

    private static string Sent(ChatRequest request) => string.Join('\n', request.Messages.Select(message => message.Content));

    private static void AssertHasNoNotes(ChatRequest request)
    {
        Assert.DoesNotContain("<notes>", Sent(request), StringComparison.Ordinal);
        Assert.DoesNotContain("Untuk setiap jawaban", Sent(request), StringComparison.Ordinal);
    }

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    private Conversation Conversation => _conversations.Conversations.Single();

    private Message Saved() => _conversations.Conversations.SelectMany(conversation => conversation.Messages).Last(message => message.Role == MessageRole.Assistant);

    private MemoryNote Remembered(string text, NoteKind kind = NoteKind.Context, int daysAgo = 0, DateOnly? validUntil = null)
    {
        var note = MemoryNote.Of(text, kind, validUntil, null, TestUser.BuiltIn, Now.AddDays(-daysAgo));
        _notes.Seed(note);
        return note;
    }

    private void PassageSaying(string text)
    {
        var document = TestDocuments.Ready("kebijakan-cuti.md");
        _documents.Seed(document);
        _index.SearchHits = [TestChunks.Hit(document.Id, 0, null, text, 0.7)];
    }

    private ChatTurns Turns(ScriptedChatModel model, ITextEmbedder? embedder, MemoryOptions? options)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddUseCasePipeline()
            .AddSingleton<IMemoryReadOnlyRepository>(_notes)
            .AddSingleton<INoteRepository>(_notes)
            .AddSingleton<IProposalRepository>(_notes)
            .AddSingleton<IMemoryUnitOfWork>(_notes)
            .AddSingleton(embedder ?? new KeywordEmbedder())
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton(options ?? new MemoryOptions())
            .AddSingleton<NoteVectors>()
            .BuildServiceProvider();
        _services.Add(services);
        return new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            new KnowledgeSender(_documents, new FakeTextEmbedder(), _index, new KnowledgeOptions()),
            AttendanceTools.Empty(),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = SystemPrompt },
            _clock)
        {
            Notes = new NotesForReplies(services.GetRequiredService<ISender>(), _clock),
        };
    }

    private async Task<List<ReplyUpdate>> AskAsync(
        string message, string source = "chat", Guid? conversation = null, ScriptedChatModel? model = null, ITextEmbedder? embedder = null, MemoryOptions? options = null)
    {
        var updates = new List<ReplyUpdate>();
        var turn = await Turns(model ?? _model, embedder, options).StartAsync(new SendChatMessageCommand(conversation, message, null, source), Ct);
        await foreach (var update in turn.Reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
