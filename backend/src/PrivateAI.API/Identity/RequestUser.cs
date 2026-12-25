using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.API.Identity;

/// <summary>The user of one request. Until people log in, always the built-in one.</summary>
internal sealed class RequestUser : ICurrentUser
{
    public UserId UserId { get; } = DefaultIdentity.User;

    public TenantId TenantId { get; } = DefaultIdentity.Tenant;
}
