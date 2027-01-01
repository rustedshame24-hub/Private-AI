using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.AskQuestion;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Notes;

/// <summary>Whole chat turns with "ingat ini: ...", with the real Chat and Memory modules. The words decide, and the application replies.</summary>
public sealed class RememberInChatTests : IDisposable
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset Now = new(2027, 1, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(300, 20, TimeSpan.FromSeconds(1));
    private static readonly SourceId Ingatan = new("notes");
    private static readonly ChatOptions Options = new() { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = "Kamu asisten." };

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryNotes _notes = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private readonly ScriptedChatModel _model = ScriptedChatModel.Replying(Stats, "Baik.");
    private readonly ServiceProvider _services;

    public RememberInChatTests() => _services = new ServiceCollection()
        .AddLogging()
        .AddUseCasePipeline()
        .AddSingleton<IConversationReadOnlyRepository>(_conversations)
        .AddSingleton<INoteRepository>(_notes)
        .AddSingleton<IProposalRepository>(_notes)
        .AddSingleton<IMemoryReadOnlyRepository>(_notes)
        .AddSingleton<IMemoryUnitOfWork>(_notes)
        .AddSingleton<IInputValidator<SaveNoteCommand>, SaveNoteValidator>()
        .AddSingleton<ITextEmbedder>(new KeywordEmbedder())
        .AddSingleton<TimeProvider>(_clock)
        .AddSingleton(new MemoryOptions())
        .AddSingleton<NoteVectors>()
        .BuildServiceProvider();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Conversation Conversation => _conversations.Conversations.Single();

    private Message Reply => Conversation.Messages[^1];

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task It_is_saved_with_its_conversation_and_the_user_can_take_it_back()
    {
        var updates = await AskAsync("Ingat ini: aku di bagian Gudang");

        var note = Assert.Single(_notes.Saved);
        Assert.Equal(("aku di bagian Gudang", NoteKind.Context, Conversation.Id), (note.Text, note.Kind, note.ConversationId));
        Assert.Empty(_model.Requests);
        Assert.Equal(new ReplySourceChosen(Ingatan, AnswerSourceChosenBy.Conversation, "Ingatan"), updates[0]);
        Assert.Equal(new NotesOfReply([], Saved: note.Id), Assert.Single(updates.OfType<ReplyNotesUsed>()).Notes);
        Assert.Equal("Tersimpan di Ingatan: \"aku di bagian Gudang\".", Reply.Content);
        Assert.Equal((Ingatan, new NotesOfReply([], Saved: note.Id)), (Reply.AnswerSource, Reply.Notes));
        Assert.Null(Reply.Sources);
        Assert.Equal(AnswerOutcome.Answered, Conversation.Messages[0].Trace!.Outcome);
    }

    [Fact]
    public async Task An_earlier_note_about_nearly_the_same_can_be_replaced_afterwards()
    {
        var earlier = Remembered("cuti aku ambil Juli");

        await AskAsync("ingat ya, cuti aku pindah ke Agustus");

        Assert.Equal(2, _notes.Saved.Count);
        Assert.Equal(earlier.Id, Reply.Notes!.MayReplace);
        Assert.Contains("Ada catatan lama yang mirip.", Reply.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Juli", Reply.Content, StringComparison.Ordinal);
    }

    /// <summary>Taking it back would delete what was there before.</summary>
    [Fact]
    public async Task What_is_there_already_is_not_something_to_take_back()
    {
        Remembered("aku di bagian Gudang");

        await AskAsync("ingat ini: aku di bagian gudang");

        Assert.Single(_notes.Saved);
        Assert.Equal(new NotesOfReply([]), Reply.Notes);
        Assert.Equal("Ini sudah ada di Ingatan: \"aku di bagian Gudang\".", Reply.Content);
    }

    [Theory]
    [InlineData("ingat ini: password wifi Rahasia123!", "password")]
    [InlineData("ingat ini", "Apa yang perlu diingat?")]
    [InlineData("tolong diingat ya", "Apa yang perlu diingat?")]
    public async Task What_cannot_be_a_note_is_refused_and_not_repeated(string message, string said)
    {
        await AskAsync(message);

        Assert.Empty(_notes.Saved);
        Assert.Contains(said, Reply.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Rahasia123", Reply.Content, StringComparison.Ordinal);
        Assert.Equal(new NotesOfReply([]), Reply.Notes);
    }

    [Fact]
    public async Task Too_long_or_one_too_many_is_refused()
    {
        await AskAsync($"ingat ini: {new string('a', 301)}");
        Assert.Contains("terlalu panjang", Reply.Content, StringComparison.Ordinal);

        for (var number = 0; number < MemoryNote.MaxPerUser; number++)
        {
            Remembered($"hal {number}");
        }

        await AskAsync("ingat ini: aku di bagian Gudang", conversation: Conversation.Id);

        Assert.StartsWith("Sudah ada 200 catatan", Reply.Content, StringComparison.Ordinal);
        Assert.Equal(MemoryNote.MaxPerUser, _notes.Saved.Count);
    }

    [Fact]
    public async Task Turned_off_nothing_is_saved()
    {
        _notes.Add(MemorySettings.Of(TestUser.BuiltIn, isOn: false, Now));

        await AskAsync("ingat ini: aku di bagian Gudang");

        Assert.Empty(_notes.Saved);
        Assert.Equal("Ingatan sedang dimatikan, jadi ini tidak disimpan. Nyalakan di halaman Ingatan.", Reply.Content);
    }

    [Fact]
    public async Task The_user_hears_that_a_question_with_it_is_not_answered()
    {
        await AskAsync("Ingat ini: aku di bagian Gudang. Siapa yang telat kemarin?");

        Assert.Equal("aku di bagian Gudang", Assert.Single(_notes.Saved).Text);
        Assert.EndsWith("Pertanyaannya belum dijawab. Kirim sebagai pesan tersendiri.", Reply.Content, StringComparison.Ordinal);
    }

    /// <summary>Nothing of a question that is tried is kept, so a note is not either.</summary>
    [Fact]
    public async Task A_question_that_is_only_tried_saves_nothing()
    {
        var handler = new AskQuestionHandler(new ReplySender(Turns(_model)), TestUser.BuiltIn, Options, _clock);

        await handler.Handle(new AskQuestionQuery("ingat ini: aku di bagian Gudang", null), Ct);

        Assert.Empty(_notes.Saved);
    }

    /// <summary>The user may choose the source themselves, and then say only what to remember.</summary>
    [Fact]
    public async Task With_the_source_chosen_the_whole_message_is_the_note()
    {
        await AskAsync("aku di bagian  Gudang", source: "notes");

        Assert.Equal("aku di bagian Gudang", Assert.Single(_notes.Saved).Text);
    }

    [Theory]
    [InlineData("kapan rapat produksi")]
    [InlineData("aku di bagian mana?")]
    public async Task With_the_source_chosen_a_question_is_still_no_note(string message)
    {
        await AskAsync(message, source: "notes");

        Assert.Empty(_notes.Saved);
        Assert.StartsWith("Sumber Ingatan hanya untuk menyimpan catatan", Reply.Content, StringComparison.Ordinal);
    }

    /// <summary>The model says that it cannot remember anything, whatever it was given.</summary>
    [Fact]
    public async Task What_is_remembered_is_listed_without_the_model_and_without_repeating_it()
    {
        await AskAsync("apa yang kamu ingat tentang aku?");
        Assert.Equal("Belum ada yang diingat. Tulis \"Ingat ini: …\" untuk menyimpan sesuatu.", Reply.Content);

        var notes = Enumerable.Range(1, 12).Select(number => Remembered($"hal {number}", daysAgo: number)).ToList();
        _notes.Seed(MemoryNote.Of("sudah lewat", NoteKind.Context, new DateOnly(2027, 1, 19), null, TestUser.BuiltIn, Now));
        await AskAsync("apa aja yang kamu ingat soal saya?", conversation: Conversation.Id);

        Assert.Empty(_model.Requests);
        Assert.Equal("Ada 12 catatan yang diingat tentang Anda. Ini 10 yang terbaru, dan sisanya ada di halaman Ingatan:", Reply.Content);
        Assert.Equal(new NotesOfReply([], Listed: [.. notes.Take(10).Select(note => note.Id)]), Reply.Notes);
        Assert.False(Reply.CanBeRated);

        _notes.Add(MemorySettings.Of(TestUser.BuiltIn, isOn: false, Now));
        await AskAsync("apa yang kamu ingat tentang aku?", conversation: Conversation.Id);
        Assert.StartsWith("Ingatan sedang dimatikan, jadi catatannya tidak dipakai.", Reply.Content, StringComparison.Ordinal);
    }

    /// <summary>So the model cannot decide to save something, and chooses as it was measured.</summary>
    [Fact]
    public async Task The_picker_never_hears_of_it()
    {
        await AskAsync("catatan rapat kemarin soal apa, kamu ingat?");

        Assert.NotEmpty(_model.Requests);
        Assert.All(_model.Requests, request => Assert.DoesNotContain("ingatan", request.Messages[0].Content, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"Kalau minggu lalu?" is still about the question before the note.</summary>
    [Fact]
    public async Task A_follow_up_goes_on_from_what_was_talked_about_before()
    {
        await AskAsync("siapa yang telat kemarin?", source: "attendance");
        await AskAsync("ingat ini: aku di bagian Gudang", conversation: Conversation.Id);
        Assert.Equal("attendance", Conversation.PreviousAnswerSource?.Value);
        var messages = Conversation.Messages.Count;
        var model = ScriptedChatModel.Replying(Stats, "Baik.");

        await AskAsync("kalau minggu lalu?", conversation: Conversation.Id, model: model);

        Assert.Equal(messages + 2, Conversation.Messages.Count);
        Assert.Equal("attendance", Reply.AnswerSource?.Value);
    }

    [Fact]
    public async Task It_is_no_answer_that_can_be_right_or_wrong()
    {
        await AskAsync("ingat ini: aku di bagian Gudang");

        Assert.False(Reply.CanBeRated);
    }

    /// <summary>What the user wanted to be remembered is told, unlike a question that a system answered.</summary>
    [Fact]
    public async Task In_a_summary_it_is_something_the_user_told()
    {
        await AskAsync("ingat ini: aku di bagian Gudang");

        var turns = Turns(_model);
        Assert.Null(Assert.Single(Exchange.Of(Conversation.Messages)).AnsweredFrom(turns.Sources));
    }

    private MemoryNote Remembered(string text, int daysAgo = 3)
    {
        var note = MemoryNote.Of(text, NoteKind.Context, null, null, TestUser.BuiltIn, Now.AddDays(-daysAgo));
        _notes.Seed(note);
        return note;
    }

    private ChatTurns Turns(ScriptedChatModel model) => new(
        _conversations,
        model,
        new ChatActivity(),
        KnowledgeSender.Empty(),
        AttendanceTools.Empty(),
        EmployeesFile.Toolbox(hr: null, _clock),
        Options,
        _clock,
        new NotesSource(_services.GetRequiredService<ISender>(), _notes, _clock));

    private async Task<List<ReplyUpdate>> AskAsync(string message, string? source = null, Guid? conversation = null, ScriptedChatModel? model = null)
    {
        var updates = new List<ReplyUpdate>();
        var turn = await Turns(model ?? _model).StartAsync(new SendChatMessageCommand(conversation, message, null, source), Ct);
        await foreach (var update in turn.Reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
