using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Memory.Domain;

/// <summary>Whether a user wants anything to be remembered. Without one it is on.</summary>
public sealed class MemorySettings
{
    private MemorySettings(UserId ownerId, TenantId tenantId, bool isOn, DateTimeOffset changedAt)
    {
        OwnerId = ownerId;
        TenantId = tenantId;
        IsOn = isOn;
        ChangedAt = changedAt;
    }

    public UserId OwnerId { get; private set; }

    public TenantId TenantId { get; private set; }

    /// <summary>While it is off no note and no earlier conversation is used. What is there stays until it is deleted.</summary>
    public bool IsOn { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public static MemorySettings Of(ICurrentUser owner, bool isOn, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(owner);

        return new MemorySettings(owner.UserId, owner.TenantId, isOn, now);
    }

    public void Turn(bool isOn, DateTimeOffset now) => (IsOn, ChangedAt) = (isOn, now);
}
