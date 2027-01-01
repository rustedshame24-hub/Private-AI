using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application;

/// <summary>
/// Loads, adds and deletes the notes of the current user, for commands; <see cref="IMemoryUnitOfWork"/> saves what changed.
/// Implemented in PrivateAI.Infrastructure.
/// </summary>
public interface INoteRepository
{
    /// <summary>Every note, the oldest first, also those that no longer hold.</summary>
    Task<IReadOnlyList<MemoryNote>> ListAsync(CancellationToken cancellationToken);

    Task<MemoryNote?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Marks a note to be inserted by the next <see cref="IMemoryUnitOfWork.SaveChangesAsync"/>.</summary>
    void Add(MemoryNote note);

    /// <summary>Deletes a note at once. Answers <c>false</c> when there is no such note.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Deletes every note of the current user at once, and answers how many there were.</summary>
    Task<int> DeleteAllAsync(CancellationToken cancellationToken);
}
