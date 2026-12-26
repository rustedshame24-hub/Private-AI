using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.API.Identity;

/// <summary>
/// The user of one request, or of one piece of background work. The built-in one, unless the host says otherwise
/// before the first use case runs.
/// </summary>
public sealed class RequestUser : ICurrentUser
{
    public UserId UserId { get; private set; } = DefaultIdentity.User;

    public TenantId TenantId { get; private set; } = DefaultIdentity.Tenant;

    /// <summary>Runs the rest of this request or work on behalf of this user.</summary>
    public void ActAs(UserId user, TenantId tenant)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(tenant);

        UserId = user;
        TenantId = tenant;
    }
}
