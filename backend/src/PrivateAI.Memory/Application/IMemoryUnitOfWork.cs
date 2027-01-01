namespace PrivateAI.Memory.Application;

/// <summary>
/// Saves what a command changed through <see cref="INoteRepository"/> or <see cref="IMemorySettingsRepository"/>, as one
/// transaction. Implemented in PrivateAI.Infrastructure.
/// </summary>
public interface IMemoryUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
