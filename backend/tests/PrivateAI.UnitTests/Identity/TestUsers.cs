using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.UnitTests.Identity;

/// <summary>A user for tests of a single request.</summary>
internal sealed record TestUser(UserId UserId, TenantId TenantId) : ICurrentUser
{
    public static readonly TestUser BuiltIn = new(DefaultIdentity.User, DefaultIdentity.Tenant);

    public static TestUser New() => new(new UserId(Guid.NewGuid()), new TenantId(Guid.NewGuid()));
}

/// <summary>Allows everything or nothing, and remembers what it was asked.</summary>
internal sealed class RecordingAccessPolicy(bool allows) : IAccessPolicy
{
    public List<(ICurrentUser User, string Module, string UseCase)> Asked { get; } = [];

    public bool Allows(ICurrentUser user, string moduleName, string useCaseName)
    {
        Asked.Add((user, moduleName, useCaseName));
        return allows;
    }
}
