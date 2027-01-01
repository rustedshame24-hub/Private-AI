using Mediator;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Memory.Application;

/// <summary>
/// "Ingat ini: …" in the chat ("Ingatan"). Recognised by the words alone (<see cref="RememberRequest"/>): the picker is never told
/// about it, so the model cannot decide to save something. The application writes the reply, and the user can take it back there.
/// </summary>
public sealed class NotesSource(ISender sender, IMemoryReadOnlyRepository memory) : IAnswerSource
{
    /// <summary>Right before the earlier conversations: "ingat ini: kemarin kita pilih QR" also refers to one.</summary>
    private const int BeforeConversations = 85;

    public AnswerSourceInfo Info { get; } = new(
        new SourceId("notes"), "Ingatan", About: "Tulis \"Ingat ini: …\", dan itu diingat di semua percakapan. Daftarnya di halaman Ingatan.");

    public PickerGuide Guide { get; } = new(BeforeConversations, Name: "ingatan", Description: "", Rules: [], Examples: []);

    public bool? IsMeantBy(string message) => RememberRequest.Read(message) is not null;

    public async Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (question.IsTried)
        {
            return Say(NoteTexts.OnlyTried);
        }

        // Without the words for it, the user chose this source for the message.
        if ((RememberRequest.Read(question.Message) ?? RememberRequest.ReadAll(question.Message)) is not { } request)
        {
            return Say(NoteTexts.NotAQuestion);
        }

        if (!await memory.IsOnAsync(cancellationToken))
        {
            return Say(NoteTexts.TurnedOff);
        }

        if (NoteRules.ProblemOf(request.Text) is { } problem)
        {
            return Say(NoteTexts.Refused(problem));
        }

        var result = await sender.Send(new SaveNoteCommand(request.Text, ConversationId: question.ConversationId), cancellationToken);
        return result.Invalid is not null
            ? Say(NoteTexts.Full) // the other rules were held against it above
            : Say(
                NoteTexts.Saved(result.Value, request.AlsoAsks),
                result.Value.IsNew ? new NotesOfReply([], result.Value.Note.Id, result.Value.MayReplace?.Id) : null);
    }

    /// <summary>"Found", as nothing was looked for: it is not one of the answers that went wrong.</summary>
    private static WrittenAnswer Say(string text, NotesOfReply? notes = null) => new(text, IsFound: true) { Notes = notes ?? new NotesOfReply([]) };
}
