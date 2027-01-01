using System.Text.RegularExpressions;
using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Memory.Application.ProposeNote;

/// <summary>
/// Use case "ask the user whether something they said should be remembered". Code takes it from their message (<see cref="UserTold"/>),
/// the model says what it is about (<see cref="KindOfProposal"/>), and only the user can make a note of it. It gives way to the next
/// reply, as both need the same model: nobody waits for a proposal.
/// </summary>
public sealed partial class ProposeNoteHandler(
    IMemoryReadOnlyRepository memory,
    INoteRepository notes,
    IProposalRepository proposals,
    IMemoryUnitOfWork unitOfWork,
    NoteVectors vectors,
    MemoryOptions options,
    ChatActivity chatActivity,
    ISender sender,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<ProposeNoteCommand, OpenProposal?>
{
    /// <summary>A message tells one or two things. The model is not asked about a whole story.</summary>
    private const int MostAsked = 3;

    /// <summary>The reply it comes after is still being closed, or somebody else's is written.</summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(20);

    /// <exception cref="PrivateAI.SharedKernel.Search.EmbeddingModelException">The embedding model failed: nobody knows then whether it was asked before.</exception>
    public async ValueTask<OpenProposal?> Handle(ProposeNoteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!await memory.IsOnAsync(cancellationToken)
            || await sender.Send(new SaidToModelQuery(command.ConversationId, command.ReplyId), cancellationToken) is not { } said
            || UserTold.In(said.Text) is not { Count: > 0 } told)
        {
            return null;
        }

        var earlier = await proposals.ListAsync(cancellationToken);
        if (earlier.FirstOrDefault(proposal => proposal.ReplyId == command.ReplyId) is { } same)
        {
            return same.Status == ProposalStatus.Open ? OpenProposal.Of(same) : null;
        }

        if (!await chatActivity.WaitUntilIdleAsync(LongestWait, cancellationToken))
        {
            return null;
        }

        using var work = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, chatActivity.NextReply);
        try
        {
            return await ProposeAsync(command, said.Model, [.. told.Take(MostAsked)], earlier, work.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<OpenProposal?> ProposeAsync(
        ProposeNoteCommand command, string model, IReadOnlyList<string> told, IReadOnlyList<MemoryProposal> earlier, CancellationToken cancellationToken)
    {
        var today = clock.Today();
        var saved = (await notes.ListAsync(cancellationToken)).Where(note => note.HoldsOn(today)).ToList();
        await vectors.FillAsync(saved, cancellationToken);
        foreach (var text in told)
        {
            var (vector, recipe) = await vectors.OfNoteAsync(text, cancellationToken);
            if (!IsKnown(text, vector, recipe, saved, earlier) && await KindOfProposal.AskAsync(sender, model, text, cancellationToken) is { } kind)
            {
                var proposal = MemoryProposal.Of(text, kind, command.ConversationId, command.ReplyId, vector, recipe, user, clock.GetUtcNow());
                proposals.Add(proposal);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return OpenProposal.Of(proposal);
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the user was asked this before, or has a note that says it. One with another number in it says something new: "anggaran 30
    /// juta" after "anggaran 20 juta". Of what was ignored no text is left, so that is ignored with any number.
    /// </summary>
    private bool IsKnown(string text, IReadOnlyList<float> vector, string recipe, IReadOnlyList<MemoryNote> saved, IReadOnlyList<MemoryProposal> earlier) =>
        saved.Any(note => IsSame(vector, note.Vector!) && !HasOtherNumber(text, note.Text))
        || earlier.Any(proposal => proposal.Vector is { } other && proposal.VectorRecipe == recipe && IsSame(vector, other) && !(proposal.Text is { } asked && HasOtherNumber(text, asked)));

    private bool IsSame(IReadOnlyList<float> one, IReadOnlyList<float> other) => NoteVectors.Likeness(one, other) >= options.MinKnownScore;

    private static bool HasOtherNumber(string text, string known) =>
        Number().Matches(text).Select(number => number.Value).Except(Number().Matches(known).Select(number => number.Value), StringComparer.Ordinal).Any();

    [GeneratedRegex(@"[0-9]+")]
    private static partial Regex Number();
}
