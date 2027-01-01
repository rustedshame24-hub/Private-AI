using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Memory.Application;

/// <summary>The input rules of a note, the same for a new one and for a change.</summary>
internal static class NoteInput
{
    public static InvalidInput? Problem(string? text, string? kind, bool mayLeaveOutKind) =>
        NoteRules.ProblemOf(text) switch
        {
            NoteProblem.Empty => new InvalidInput("text", "Text must not be empty."),
            NoteProblem.TooLong => new InvalidInput("text", $"Text must be at most {MemoryNote.MaxTextLength} characters."),
            NoteProblem.Secret => new InvalidInput("text", "Text looks like it has a password, a token or a key, which is not remembered."),
            _ => (kind is null && mayLeaveOutKind) || EnumCode.TryRead<NoteKind>(kind, out _)
                ? null
                : new InvalidInput("kind", $"Kind must be one of: {string.Join(", ", EnumCode.All<NoteKind>())}."),
        };
}
