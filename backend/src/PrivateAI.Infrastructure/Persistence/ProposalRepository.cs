using Microsoft.EntityFrameworkCore;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IProposalRepository"/> on PostgreSQL via EF Core.</summary>
internal sealed class ProposalRepository(ChatDbContext db) : IProposalRepository
{
    public async Task<IReadOnlyList<MemoryProposal>> ListAsync(CancellationToken cancellationToken) =>
        await db.MemoryProposals.OrderBy(proposal => proposal.Id).ToListAsync(cancellationToken);

    public Task<MemoryProposal?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.MemoryProposals.SingleOrDefaultAsync(proposal => proposal.Id == id, cancellationToken);

    public void Add(MemoryProposal proposal) => db.MemoryProposals.Add(proposal);

    public Task DeleteAllAsync(CancellationToken cancellationToken) => db.MemoryProposals.ExecuteDeleteAsync(cancellationToken);
}
