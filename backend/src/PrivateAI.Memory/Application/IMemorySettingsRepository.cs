using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application;

/// <summary>Loads and adds the settings of the current user, for commands; <see cref="IMemoryUnitOfWork"/> saves them. Implemented in PrivateAI.Infrastructure.</summary>
public interface IMemorySettingsRepository
{
    /// <summary><c>null</c> when the user never changed them.</summary>
    Task<MemorySettings?> GetAsync(CancellationToken cancellationToken);

    void Add(MemorySettings settings);
}
