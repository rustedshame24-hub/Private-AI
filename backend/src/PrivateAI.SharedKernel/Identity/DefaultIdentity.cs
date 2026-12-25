namespace PrivateAI.SharedKernel.Identity;

/// <summary>
/// The one user and tenant there are until people log in (R7 of the refactoring plan). Data from before owners were
/// recorded belongs to them too, so these values never change: the migration AddOwnerAndTenant wrote them.
/// </summary>
public static class DefaultIdentity
{
    public static readonly UserId User = new(new Guid("00000000-0000-0000-0000-000000000001"));

    public static readonly TenantId Tenant = new(new Guid("00000000-0000-0000-0000-000000000002"));
}
