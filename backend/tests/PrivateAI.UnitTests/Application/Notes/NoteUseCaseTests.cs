using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.ChangeNote;
using PrivateAI.Memory.Application.DeleteAllNotes;
using PrivateAI.Memory.Application.DeleteNote;
using PrivateAI.Memory.Application.ListNotes;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.Memory.Application.TurnMemoryOnOrOff;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;

namespace PrivateAI.UnitTests.Application.Notes;

/// <summary>
/// What a user wants to be remembered, through the real pipeline. Two notes are alike when they share a keyword (<see cref="KeywordEmbedder"/>).
/// </summary>
public sealed class NoteUseCaseTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 1, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryNotes _notes = new();
    private readonly InMemoryConversationRepository _conversations = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private ServiceProvider _services;

    public NoteUseCaseTests() => _services = Services(new KeywordEmbedder());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _services.Dispose();

    [Theory]
    [InlineData("jawab singkat saja", NoteKind.Preference)]
    [InlineData("panggil aku Ardi", NoteKind.Preference)]
    [InlineData("jangan pakai emoji", NoteKind.Preference)]
    [InlineData("aku lebih suka penjelasan dengan contoh", NoteKind.Preference)]
    [InlineData("pakai bahasa santai", NoteKind.Preference)]
    [InlineData("aku mau dipanggil Pak Ardi", NoteKind.Preference)]
    [InlineData("aku alergi kacang", NoteKind.Context)]
    [InlineData("aku tanggung jawab mesin M-05 di gedung B", NoteKind.Context)]
    [InlineData("aku lagi belajar bahasa Jepang", NoteKind.Context)]
    [InlineData("aku suka kopi tanpa gula", NoteKind.Context)]
    [InlineData("kita pilih RTX 4070 Ti buat PC AI", NoteKind.Decision)]
    [InlineData("label rak jadinya pakai QR", NoteKind.Decision)]
    public async Task The_words_say_what_kind_of_note_it_is(string text, NoteKind kind) => Assert.Equal(kind, (await SaveAsync(text)).Note.Kind);

    [Fact]
    public async Task It_is_kept_as_it_was_written_with_when_and_where()
    {
        var conversation = Conversation.Start(DefaultIdentity.User, DefaultIdentity.Tenant, "Halo", Now);
        _conversations.Seed(conversation);

        var saved = await SaveAsync(new SaveNoteCommand("  aku alergi\n kacang ", "decision", new DateOnly(2027, 6, 1), conversation.Id));

        Assert.Equal(new SavedNote(saved.Note.Id, "aku alergi kacang", NoteKind.Decision, new DateOnly(2027, 6, 1), conversation.Id, Now, Now), saved.Note);
        var listed = Assert.Single((await SendAsync(new ListNotesQuery())).Notes);
        Assert.Equal((saved.Note, "Halo", false), (listed.Note, listed.ConversationTitle, listed.IsOver));
    }

    /// <summary>A note tells where it was said, and goes with that conversation: it has to be the user's own.</summary>
    [Fact]
    public async Task A_conversation_that_is_not_there_is_refused()
    {
        var result = await SendAsync(new SaveNoteCommand("aku alergi kacang", ConversationId: Guid.CreateVersion7()));

        Assert.Equal("conversationId", result.Invalid!.Field);
        Assert.Empty(_notes.Saved);
    }

    [Theory]
    [InlineData(" ", null, "text")]
    [InlineData("password wifi: rahasia", null, "text")]
    [InlineData("aku alergi kacang", "Context", "kind")]
    public async Task What_breaks_a_rule_is_refused(string text, string? kind, string field)
    {
        Assert.Equal(field, (await SendAsync(new SaveNoteCommand(text, kind))).Invalid!.Field);
        Assert.Empty(_notes.Saved);
    }

    /// <summary>Saved all the same: only the user knows whether the new one takes the place of the other.</summary>
    [Fact]
    public async Task An_earlier_note_about_nearly_the_same_is_named()
    {
        await SaveAsync("sandi pintu gudang diganti Pak Budi");
        var earlier = await SaveAsync("cuti tahunan aku ambil Juli");

        var saved = await SaveAsync("cuti tahunan aku pindah ke Agustus");

        Assert.Equal(earlier.Note, saved.MayReplace);
        Assert.Equal(3, _notes.Saved.Count);
    }

    [Fact]
    public async Task Neither_one_that_is_over_nor_one_about_something_else_is()
    {
        await SaveAsync(new SaveNoteCommand("cuti tahunan aku ambil Januari", ValidUntil: new DateOnly(2027, 1, 19)));
        await SaveAsync("aku sering lembur");

        Assert.Null((await SaveAsync("cuti tahunan aku ambil Juli")).MayReplace);
    }

    [Fact]
    public async Task Said_twice_it_is_one_note()
    {
        var first = await SaveAsync("Aku alergi kacang");
        var again = await SaveAsync("aku alergi  kacang");

        Assert.Equal(new NoteSaved(first.Note, null, IsNew: false), again);
        Assert.Single(_notes.Saved);
    }

    /// <summary>What the user asks for does not need the model; the note is compared when the model is back.</summary>
    [Fact]
    public async Task It_is_saved_while_the_embedding_model_is_down()
    {
        await _services.DisposeAsync();
        _services = Services(KeywordEmbedder.Failing(new EmbeddingModelException(EmbeddingModelError.Unavailable, "down")));

        await SaveAsync("cuti tahunan aku ambil Juli");

        Assert.Null((await SaveAsync("cuti tahunan aku pindah ke Agustus")).MayReplace);
        Assert.All(_notes.Saved, note => Assert.Null(note.Vector));
        Assert.Equal(2, _notes.Saved.Count);
    }

    [Fact]
    public async Task There_is_an_end_to_how_many()
    {
        _notes.Seed([.. Enumerable.Range(0, MemoryNote.MaxPerUser).Select(number =>
            MemoryNote.Of($"hal {number}", NoteKind.Context, null, null, Identity.TestUser.BuiltIn, Now))]);

        Assert.Contains("Delete some first", (await SendAsync(new SaveNoteCommand("satu lagi"))).Invalid!.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_change_replaces_the_whole_note_and_what_it_was_compared_by()
    {
        var note = (await SaveAsync(new SaveNoteCommand("cuti aku ambil Juli", ValidUntil: new DateOnly(2027, 7, 31)))).Note;
        _clock.Now = Now.AddDays(1);

        var changed = (await SendAsync(new ChangeNoteCommand(note.Id, "aku sering lembur", "preference", null))).Value;

        Assert.Equal(note with { Text = "aku sering lembur", Kind = NoteKind.Preference, ValidUntil = null, ChangedAt = Now.AddDays(1) }, changed);
        Assert.Null(Assert.Single(_notes.Saved).Vector);
        Assert.Equal("text", (await SendAsync(new ChangeNoteCommand(note.Id, "", "context", null))).Invalid!.Field);
        Assert.Equal("kind", (await SendAsync(new ChangeNoteCommand(note.Id, "aku sering lembur", null, null))).Invalid!.Field);
        Assert.Null((await SendAsync(new ChangeNoteCommand(Guid.CreateVersion7(), "aku sering lembur", "context", null))).Value);
    }

    [Fact]
    public async Task The_list_says_which_no_longer_hold()
    {
        await SaveAsync(new SaveNoteCommand("cuti sampai kemarin", ValidUntil: new DateOnly(2027, 1, 19)));
        await SaveAsync(new SaveNoteCommand("lembur sampai hari ini", ValidUntil: new DateOnly(2027, 1, 20)));

        var notes = (await SendAsync(new ListNotesQuery())).Notes;

        Assert.True(notes.Single(note => note.Note.Text == "cuti sampai kemarin").IsOver);
        Assert.False(notes.Single(note => note.Note.Text == "lembur sampai hari ini").IsOver);
    }

    [Fact]
    public async Task Notes_are_forgotten_one_by_one_or_all_at_once()
    {
        var note = (await SaveAsync("aku alergi kacang")).Note;
        await SaveAsync("aku sering lembur");
        await SaveAsync("cuti aku ambil Juli");

        Assert.True(await SendAsync(new DeleteNoteCommand(note.Id)));
        Assert.False(await SendAsync(new DeleteNoteCommand(note.Id)));
        Assert.Equal(2, await SendAsync(new DeleteAllNotesCommand()));
        Assert.Empty(_notes.Saved);
    }

    [Fact]
    public async Task It_is_on_until_the_user_turns_it_off_which_deletes_nothing()
    {
        await SaveAsync("aku alergi kacang");
        Assert.True((await SendAsync(new ListNotesQuery())).IsOn);

        await SendAsync(new TurnMemoryOnOrOffCommand(IsOn: false));
        var off = await SendAsync(new ListNotesQuery());
        await SendAsync(new TurnMemoryOnOrOffCommand(IsOn: true));

        Assert.False(off.IsOn);
        Assert.Single(off.Notes);
        Assert.True((await SendAsync(new ListNotesQuery())).IsOn);
    }

    private Task<NoteSaved> SaveAsync(string text) => SaveAsync(new SaveNoteCommand(text));

    private async Task<NoteSaved> SaveAsync(SaveNoteCommand command) => (await SendAsync(command)).Value;

    private async Task<T> SendAsync<T>(IRequest<T> message)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(message, Ct);
    }

    private async Task<T> SendAsync<T>(ICommand<T> message)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(message, Ct);
    }

    private async Task<T> SendAsync<T>(IQuery<T> message)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(message, Ct);
    }

    private ServiceProvider Services(ITextEmbedder embedder) =>
        new ServiceCollection()
            .AddLogging()
            .AddUseCasePipeline()
            .AddSingleton<IConversationReadOnlyRepository>(_conversations)
            .AddSingleton<INoteRepository>(_notes)
            .AddSingleton<IProposalRepository>(_notes)
            .AddSingleton<IMemorySettingsRepository>(_notes)
            .AddSingleton<IMemoryReadOnlyRepository>(_notes)
            .AddSingleton<IMemoryUnitOfWork>(_notes)
            .AddSingleton<IInputValidator<SaveNoteCommand>, SaveNoteValidator>()
            .AddSingleton<IInputValidator<ChangeNoteCommand>, ChangeNoteValidator>()
            .AddSingleton(embedder)
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton(new MemoryOptions())
            .AddScoped<NoteVectors>()
            .BuildServiceProvider();
}
