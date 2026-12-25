using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.TestSupport;

/// <summary>A user for tests.</summary>
public sealed record FixedUser(UserId UserId, TenantId TenantId) : ICurrentUser
{
    public static readonly FixedUser BuiltIn = new(DefaultIdentity.User, DefaultIdentity.Tenant);

    /// <summary>Someone in an organisation of their own.</summary>
    public static FixedUser New() => new(new UserId(Guid.NewGuid()), new TenantId(Guid.NewGuid()));

    /// <summary>Someone else in the same organisation.</summary>
    public FixedUser Colleague() => this with { UserId = new UserId(Guid.NewGuid()) };
}
