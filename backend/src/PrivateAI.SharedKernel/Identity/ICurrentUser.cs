namespace PrivateAI.SharedKernel.Identity;

/// <summary>
/// On whose behalf the current request, or the current piece of background work, runs. Decides which data it sees and
/// who owns what it creates.
/// </summary>
public interface ICurrentUser
{
    UserId UserId { get; }

    TenantId TenantId { get; }
}
