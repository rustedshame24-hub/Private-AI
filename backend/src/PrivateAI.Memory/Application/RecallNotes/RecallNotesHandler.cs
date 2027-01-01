using Mediator;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Questions;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Memory.Application.RecallNotes;

/// <summary>
/// Use case "what is there to remember for this question": how the user wants to be answered always, and anything else when it is
/// about the same as the question.
/// </summary>
public sealed class RecallNotesHandler(
    IMemoryReadOnlyRepository memory, INoteRepository repository, IMemoryUnitOfWork unitOfWork, NoteVectors vectors, MemoryOptions options, TimeProvider clock)
    : ICommandHandler<RecallNotesCommand, RecalledNotes>
{
    /// <summary>A small model loses the question among many notes.</summary>
    private const int MaxNotes = 5;

    /// <summary>So that they leave room for the notes about the question.</summary>
    private const int MaxPreferences = 3;

    /// <summary>The most they take of what the model can see.</summary>
    private const int MaxTokens = 300;

    /// <summary>A pasted text is about what its beginning says.</summary>
    private const int MaxQuestionCharacters = 1000;

    public async ValueTask<RecalledNotes> Handle(RecallNotesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!await memory.IsOnAsync(cancellationToken))
        {
            return new RecalledNotes([]);
        }

        var today = clock.Today();
        var notes = (await repository.ListAsync(cancellationToken)).Where(note => note.HoldsOn(today)).ToList();
        var preferences = notes.Where(note => note.Kind == NoteKind.Preference).OrderByDescending(note => note.ChangedAt).Take(MaxPreferences).ToList();
        var others = notes.Where(note => note.Kind != NoteKind.Preference).ToList();
        try
        {
            var relevant = others.Count == 0 || SmallTalk.Is(command.Question) ? [] : await FindRelevantAsync(command.Question, others, cancellationToken);
            return new RecalledNotes(Fitting([.. preferences, .. relevant]));
        }
        catch (EmbeddingModelException exception)
        {
            return new RecalledNotes(Fitting(preferences), exception);
        }
    }

    /// <summary>The closest first, each after the later notes about the same: one that was corrected may not come without its correction.</summary>
    private async Task<IReadOnlyList<MemoryNote>> FindRelevantAsync(string question, List<MemoryNote> notes, CancellationToken cancellationToken)
    {
        if (await vectors.FillAsync(notes, cancellationToken))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var asked = await vectors.OfQuestionAsync(question.Length > MaxQuestionCharacters ? question[..MaxQuestionCharacters] : question, cancellationToken);
        return
        [
            .. notes
                .Select(note => (Note: note, Likeness: NoteVectors.Likeness(asked, note.Vector!)))
                .Where(match => match.Likeness >= options.MinNoteScore)
                .OrderByDescending(match => match.Likeness)
                .SelectMany(match => notes
                    .Where(later => later.ChangedAt > match.Note.ChangedAt && NoteVectors.Likeness(later.Vector!, match.Note.Vector!) >= options.MinSameScore)
                    .OrderByDescending(later => later.ChangedAt)
                    .Append(match.Note))
                .Distinct(),
        ];
    }

    /// <summary>As many as there is room for, from the first, and then the oldest first.</summary>
    private static List<SavedNote> Fitting(IReadOnlyList<MemoryNote> notes)
    {
        var tokens = 0;
        return
        [
            .. notes
                .Take(MaxNotes)
                .TakeWhile(note => (tokens += TokenEstimate.Of(note.Text)) <= MaxTokens)
                .OrderBy(note => note.ChangedAt)
                .Select(SavedNote.Of),
        ];
    }
}
