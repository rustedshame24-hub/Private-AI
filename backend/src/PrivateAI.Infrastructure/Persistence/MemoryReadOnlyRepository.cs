using Microsoft.EntityFrameworkCore;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.ListNotes;
using PrivateAI.Memory.Application.ProposeNote;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IMemoryReadOnlyRepository"/> on PostgreSQL via EF Core. Nothing is tracked, and the vectors are not read.</summary>
internal sealed class MemoryReadOnlyRepository(ChatDbContext db) : IMemoryReadOnlyRepository
{
    public async Task<bool> IsOnAsync(CancellationToken cancellationToken) =>
        !await db.MemorySettings.AnyAsync(settings => !settings.IsOn, cancellationToken);

    public async Task<IReadOnlyList<SavedNote>> ListNotesAsync(CancellationToken cancellationToken) =>
        await db.MemoryNotes
            .AsNoTracking()
            .OrderByDescending(note => note.ChangedAt)
            .ThenByDescending(note => note.Id)
            .Select(note => new SavedNote(note.Id, note.Text, note.Kind, note.ValidUntil, note.ConversationId, note.CreatedAt, note.ChangedAt))
            .ToListAsync(cancellationToken);

    public async Task<ProposalsSoFar> ReadProposalsAsync(CancellationToken cancellationToken)
    {
        var counts = await db.MemoryProposals
            .GroupBy(proposal => proposal.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Status, group => group.Count, cancellationToken);
        var open = !counts.ContainsKey(ProposalStatus.Open)
            ? []
            : await db.MemoryProposals
                .AsNoTracking()
                .Where(proposal => proposal.Status == ProposalStatus.Open)
                .OrderBy(proposal => proposal.Id)
                .Select(proposal => new OpenProposal(proposal.Id, proposal.ConversationId, proposal.ReplyId, proposal.Text!, proposal.Kind))
                .ToListAsync(cancellationToken);
        return new ProposalsSoFar(open, counts.GetValueOrDefault(ProposalStatus.Saved), counts.GetValueOrDefault(ProposalStatus.Ignored));
    }
}
