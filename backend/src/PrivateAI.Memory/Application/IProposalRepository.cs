using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application;

/// <summary>
/// Loads, adds and deletes what was proposed to the current user, for commands; <see cref="IMemoryUnitOfWork"/> saves what changed.
/// Implemented in PrivateAI.Infrastructure.
/// </summary>
public interface IProposalRepository
{
    /// <summary>Every proposal, also those the user decided on.</summary>
    Task<IReadOnlyList<MemoryProposal>> ListAsync(CancellationToken cancellationToken);

    Task<MemoryProposal?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Marks a proposal to be inserted by the next <see cref="IMemoryUnitOfWork.SaveChangesAsync"/>.</summary>
    void Add(MemoryProposal proposal);

    /// <summary>Deletes every proposal of the current user at once.</summary>
    Task DeleteAllAsync(CancellationToken cancellationToken);
}
