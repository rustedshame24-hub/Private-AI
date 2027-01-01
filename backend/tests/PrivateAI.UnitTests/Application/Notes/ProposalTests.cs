using System.Runtime.CompilerServices;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.DeleteAllNotes;
using PrivateAI.Memory.Application.IgnoreProposal;
using PrivateAI.Memory.Application.ListNotes;
using PrivateAI.Memory.Application.ProposeNote;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.Memory.Application.TurnMemoryOnOrOff;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;

namespace PrivateAI.UnitTests.Application.Notes;

/// <summary>
/// What the user is asked to have remembered, through the real pipeline. Two texts are alike when they share a keyword (<see cref="KeywordEmbedder"/>).
/// </summary>
public sealed class ProposalTests : IDisposable
{
    private const string Told = "aku sering lembur di gudang";

    private static readonly DateTimeOffset Now = new(2027, 1, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Cost = new(1, 1, TimeSpan.FromSeconds(1));

    private readonly InMemoryNotes _notes = new();
    private readonly InMemoryConversationRepository _conversations = new();
    private readonly ChatActivity _activity = new();
    private ScriptedChatModel _model = Says("their work");
    private ServiceProvider _services;

    public ProposalTests() => _services = Services(_model);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task What_the_user_told_is_proposed_in_their_own_words_and_not_saved()
    {
        var (conversation, reply) = Answered($"{Told}, cara bagi waktunya gimana?");

        var proposal = await ProposeAsync(conversation, reply);

        Assert.Equal(new OpenProposal(proposal!.Id, conversation.Id, reply.Id, Told, NoteKind.Context), proposal);
        Assert.Empty(_notes.Saved);
        Assert.Equal([proposal], (await SendAsync(new ListNotesQuery())).Proposals.Open);
    }

    /// <summary>It reads nothing but what the user told: not their question, and not its own reply.</summary>
    [Fact]
    public async Task The_model_only_says_what_it_is_about()
    {
        var (conversation, reply) = Answered($"{Told}, cara bagi waktunya gimana?");

        await ProposeAsync(conversation, reply);

        var request = Assert.Single(_model.Requests);
        Assert.Equal(new ChatTurn(ChatRole.User, $"They said: \"{Told}\""), request.Messages[^1]);
        Assert.Equal(new ChatTurn(ChatRole.User, "They said: \"aku teknisi listrik di pabrik kertas\""), request.Messages[1]);
        Assert.Equal(new ChatTurn(ChatRole.Assistant, "their work"), request.Messages[2]);
        Assert.DoesNotContain(request.Messages, turn => turn.Content.Contains("waktunya", StringComparison.Ordinal));
        Assert.Equal((0, "llama", 16), (request.Temperature, request.Model, request.MaxReplyTokens));
    }

    /// <summary>As llama3.1:8b put it. A note on how to answer is read for every question, so the user's own words have to say that it is one.</summary>
    [Theory]
    [InlineData("aku kerja di gudang", "their work", NoteKind.Context)]
    [InlineData("kami produksi botol plastik", "what they produce", NoteKind.Context)]
    [InlineData("aku buta warna merah hijau", "a condition", NoteKind.Context)]
    [InlineData("kami sepakat pakai PT Maju", "what they agreed on", NoteKind.Decision)]
    [InlineData("kami libur tiap Minggu", "an agreement", NoteKind.Decision)]
    [InlineData("di tempat kami lembur dibatasi 3 jam", "a rule at work", NoteKind.Context)]
    [InlineData("aku lagi belajar Python", "their study", NoteKind.Context)]
    [InlineData("pabrik kami di Cikarang", "their location", NoteKind.Context)]
    [InlineData("anggaran PC-nya sudah disetujui 30 juta", "a budget", NoteKind.Decision)]
    [InlineData("panggil aku Ardi aja", "their work", NoteKind.Preference)]
    [InlineData("mulai sekarang jawab pakai bahasa Inggris", "I'll respond in English from now on", NoteKind.Preference)]
    [InlineData("aku selalu butuh contoh angka", "how they always want to be answered", NoteKind.Preference)]
    [InlineData("semua laporan kami masih ditulis tangan", "how they always want to be answered", NoteKind.Context)]
    public async Task What_it_is_about_says_what_kind_of_note_it_would_be(string told, string about, NoteKind kind)
    {
        await ModelSaysAsync(about);
        var (conversation, reply) = Answered(told);

        Assert.Equal(kind, (await ProposeAsync(conversation, reply))!.Kind);
    }

    [Theory]
    [InlineData("a feeling now")]
    [InlineData("their plan for today")]
    [InlineData("about one answer")]
    [InlineData("a change of topic")]
    [InlineData("they are grateful")]
    [InlineData("somebody else")]
    [InlineData("their question")]
    [InlineData("")]
    public async Task What_does_not_last_is_not_proposed(string about)
    {
        await ModelSaysAsync(about);
        var (conversation, reply) = Answered(Told);

        Assert.Null(await ProposeAsync(conversation, reply));
        Assert.Empty(_notes.Proposals);
    }

    /// <summary>The rule reads the words of the examples the way they were meant.</summary>
    [Theory]
    [InlineData("aku lagi di jalan", "their location")]
    [InlineData("kami sedang makan siang", "their activity")]
    [InlineData("aku setuju banget", "agreement")]
    public void What_they_are_doing_just_now_does_not_last(string told, string about) => Assert.Null(KindOfProposal.KindOf(told, about));

    [Fact]
    public void Every_example_lasts_or_passes()
    {
        string[] passing = ["a question now", "a feeling now", "a doubt now", "tomorrow only", "about one answer", "today only", "somebody else"];

        Assert.Equal(24, KindOfProposal.Examples.Count);
        Assert.All(KindOfProposal.Examples, example => Assert.Equal(passing.Contains(example.Description), KindOfProposal.KindOf(example.Text, example.Description) is null));
    }

    [Fact]
    public async Task Of_two_things_the_one_that_lasts_is_proposed()
    {
        await ModelSaysAsync("a feeling now", "their health");
        var (conversation, reply) = Answered("aku capek banget. aku alergi kacang. menu lembur apa?");

        Assert.Equal("aku alergi kacang", (await ProposeAsync(conversation, reply))!.Text);
    }

    [Fact]
    public async Task A_question_does_not_need_the_model()
    {
        var (conversation, reply) = Answered("apa itu kaizen?");

        Assert.Null(await ProposeAsync(conversation, reply));
        Assert.Empty(_model.Requests);
    }

    /// <summary>Data is asked for, not told: "aku di gudang" in such a question only says which data.</summary>
    [Fact]
    public async Task Nothing_is_proposed_after_a_reply_from_anywhere_else_than_the_model()
    {
        var replies = new[]
        {
            Answered(Told, reply => reply.AddAssistantMessage("Ada 3.", "llama", Cost, Now, toolCalls: [], answerSource: new SourceId("gudang"))),
            Answered(Told, reply => reply.AddAssistantMessage("Lihat [1].", "llama", Cost, Now, sources: [], answerSource: BuiltInSources.Documents)),
            Answered(Told, reply => reply.AddAssistantMessage("Tersimpan.", "llama", Cost, Now, answerSource: new SourceId("notes"), notes: new NotesOfReply([], Saved: Guid.CreateVersion7()))),
            Answered(Told, reply => reply.AddAssistantMessage("A atau B?", "llama", Cost, Now, answerSource: BuiltInSources.Chat, choices: [new MessageChoice("A", "a"), new MessageChoice("B", "b")])),
        };

        foreach (var (conversation, reply) in replies)
        {
            Assert.Null(await ProposeAsync(conversation, reply));
        }

        Assert.Empty(_model.Requests);
    }

    [Fact]
    public async Task Nothing_is_proposed_once_the_conversation_went_on_or_for_a_reply_that_is_not_there()
    {
        var (conversation, reply) = Answered(Told);
        var (_, other) = Answered(Told);
        Assert.Null(await ProposeAsync(conversation, other));
        Assert.Null(await SendAsync(new ProposeNoteCommand(Guid.CreateVersion7(), reply.Id)));

        conversation.AddUserMessage("lanjut", Now);

        Assert.Null(await ProposeAsync(conversation, reply));
        Assert.Empty(_model.Requests);
    }

    [Fact]
    public async Task Nothing_is_proposed_while_remembering_is_off_and_what_was_is_not_shown()
    {
        var (first, firstReply) = Answered(Told);
        await ProposeAsync(first, firstReply);
        await SendAsync(new TurnMemoryOnOrOffCommand(IsOn: false));
        var (conversation, reply) = Answered("aku ambil cuti tiap Juli");

        Assert.Null(await ProposeAsync(conversation, reply));
        Assert.Empty((await SendAsync(new ListNotesQuery())).Proposals.Open);
        Assert.Single(_model.Requests);
    }

    [Fact]
    public async Task What_a_note_says_already_is_not_asked_unless_a_number_in_it_changed()
    {
        await SendAsync(new SaveNoteCommand("aku lembur 2 jam sehari"));
        var (conversation, reply) = Answered("aku biasa lembur 2 jam");
        Assert.Null(await ProposeAsync(conversation, reply));
        Assert.Empty(_model.Requests);

        var (later, laterReply) = Answered("aku sekarang lembur 4 jam");
        Assert.Equal("aku sekarang lembur 4 jam", (await ProposeAsync(later, laterReply))!.Text);
    }

    [Fact]
    public async Task What_was_ignored_is_not_asked_again_and_leaves_no_text()
    {
        var (conversation, reply) = Answered("aku lembur 2 jam sehari");
        var proposal = await ProposeAsync(conversation, reply);

        Assert.True(await SendAsync(new IgnoreProposalCommand(proposal!.Id)));

        var ignored = Assert.Single(_notes.Proposals);
        Assert.Equal((ProposalStatus.Ignored, null, Now), (ignored.Status, ignored.Text, ignored.DecidedAt));
        Assert.NotNull(ignored.Vector);
        var (later, laterReply) = Answered("aku sekarang lembur 4 jam");
        Assert.Null(await ProposeAsync(later, laterReply));
        Assert.Single(_model.Requests);
        Assert.Equal(new ProposalsSoFar([], Saved: 0, Ignored: 1), (await SendAsync(new ListNotesQuery())).Proposals, SameCounts);
        Assert.False(await SendAsync(new IgnoreProposalCommand(Guid.CreateVersion7())));
    }

    [Fact]
    public async Task Asked_twice_about_one_reply_it_is_the_same_proposal_until_it_is_decided()
    {
        var (conversation, reply) = Answered(Told);

        var first = await ProposeAsync(conversation, reply);
        Assert.Equal(first, await ProposeAsync(conversation, reply));
        await SendAsync(new IgnoreProposalCommand(first!.Id));

        Assert.Null(await ProposeAsync(conversation, reply));
        Assert.Single(_model.Requests);
    }

    /// <summary>The user may put it in other words first. Where it was said is known, so that it goes with that conversation.</summary>
    [Fact]
    public async Task Saving_it_makes_a_note_and_answers_the_proposal()
    {
        var (conversation, reply) = Answered(Told);
        var proposal = await ProposeAsync(conversation, reply);
        var command = new SaveNoteCommand("aku lembur tiap Jumat", "decision", ProposalId: proposal!.Id);

        var note = (await SendAsync(command)).Value.Note;
        var again = (await SendAsync(command)).Value;

        Assert.Equal(("aku lembur tiap Jumat", NoteKind.Decision, (Guid?)conversation.Id), (note.Text, note.Kind, note.ConversationId));
        Assert.Equal((note, false), (again.Note, again.IsNew));
        var saved = Assert.Single(_notes.Proposals);
        Assert.Equal((ProposalStatus.Saved, null, null), (saved.Status, saved.Text, saved.Vector));
        Assert.Equal(new ProposalsSoFar([], Saved: 1, Ignored: 0), (await SendAsync(new ListNotesQuery())).Proposals, SameCounts);
    }

    [Fact]
    public async Task What_cannot_be_a_note_leaves_the_proposal_open()
    {
        var (conversation, reply) = Answered(Told);
        var proposal = await ProposeAsync(conversation, reply);

        Assert.Equal("text", (await SendAsync(new SaveNoteCommand("password wifi: rahasia", ProposalId: proposal!.Id))).Invalid!.Field);
        Assert.Equal("proposalId", (await SendAsync(new SaveNoteCommand(Told, ProposalId: Guid.CreateVersion7()))).Invalid!.Field);

        Assert.Equal(ProposalStatus.Open, Assert.Single(_notes.Proposals).Status);
        Assert.Empty(_notes.Saved);
    }

    [Fact]
    public async Task Forgetting_everything_forgets_what_was_proposed_too()
    {
        var (conversation, reply) = Answered(Told);
        await ProposeAsync(conversation, reply);

        await SendAsync(new DeleteAllNotesCommand());

        Assert.Empty(_notes.Proposals);
    }

    /// <summary>Both need the same model, and somebody is waiting for the reply.</summary>
    [Fact]
    public async Task It_gives_way_to_the_next_reply()
    {
        var waiting = new WaitingModel();
        await _services.DisposeAsync();
        _services = Services(waiting);
        var (conversation, reply) = Answered(Told);

        var proposing = ProposeAsync(conversation, reply);
        await waiting.Asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        using (_activity.BeginReply())
        {
            Assert.Null(await proposing.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        }

        Assert.Empty(_notes.Proposals);
    }

    [Fact]
    public async Task It_waits_until_the_reply_before_it_is_closed()
    {
        var (conversation, reply) = Answered(Told);
        var writing = _activity.BeginReply();

        var proposing = ProposeAsync(conversation, reply);
        Assert.False(proposing.IsCompleted);
        writing.Dispose();

        Assert.NotNull(await proposing);
    }

    private static readonly IEqualityComparer<ProposalsSoFar> SameCounts = EqualityComparer<ProposalsSoFar>.Create(
        (one, other) => (one!.Open.Count, one.Saved, one.Ignored) == (other!.Open.Count, other.Saved, other.Ignored), so => so.Saved);

    private static ScriptedChatModel Says(params string[] about) =>
        ScriptedChatModel.Rounds([.. about.Select(kind => (IReadOnlyList<ChatStreamUpdate>)[new ChatTextDelta(kind), new ChatCompleted(Cost)])]);

    private async Task ModelSaysAsync(params string[] about)
    {
        await _services.DisposeAsync();
        _services = Services(_model = Says(about));
    }

    private (Conversation Conversation, Message Reply) Answered(string message, Func<Conversation, Message>? answer = null)
    {
        var conversation = Conversation.Start(DefaultIdentity.User, DefaultIdentity.Tenant, message, Now);
        var reply = answer?.Invoke(conversation) ?? conversation.AddAssistantMessage("Begini caranya.", "llama", Cost, Now, answerSource: BuiltInSources.Chat);
        _conversations.Seed(conversation);
        return (conversation, reply);
    }

    private Task<OpenProposal?> ProposeAsync(Conversation conversation, Message reply) => SendAsync(new ProposeNoteCommand(conversation.Id, reply.Id));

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

    private ServiceProvider Services(IChatModel model) =>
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
            .AddSingleton<ITextEmbedder>(new KeywordEmbedder())
            .AddSingleton<TimeProvider>(new FixedTimeProvider(Now))
            .AddSingleton(new MemoryOptions())
            .AddSingleton(new ChatOptions { DefaultModel = "llama", AllowedModels = ["llama"], SystemPrompt = "You help." })
            .AddSingleton(_activity)
            .AddSingleton(model)
            .AddSingleton(new AnswerSources([new ChatSource()], AnswerSourceSettings.Standard))
            .AddScoped<NoteVectors>()
            .BuildServiceProvider();

    /// <summary>Answers only when it is cancelled.</summary>
    private sealed class WaitingModel : IChatModel
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Asked.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            yield break;
        }
    }
}
