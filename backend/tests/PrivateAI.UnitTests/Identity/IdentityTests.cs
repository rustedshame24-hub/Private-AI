using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.UnitTests.Identity;

public sealed class IdentityTests
{
    /// <summary>An empty id is a forgotten one: everything saved with it would belong to nobody, together.</summary>
    [Fact]
    public void An_id_is_never_empty()
    {
        Assert.Throws<ArgumentException>(() => new UserId(Guid.Empty));
        Assert.Throws<ArgumentException>(() => new TenantId(Guid.Empty));
    }

    /// <summary>The migration wrote these into existing rows, so changing them would hide everyone's data.</summary>
    [Fact]
    public void The_built_in_user_and_tenant_never_change()
    {
        Assert.Equal(new Guid("00000000-0000-0000-0000-000000000001"), DefaultIdentity.User.Value);
        Assert.Equal(new Guid("00000000-0000-0000-0000-000000000002"), DefaultIdentity.Tenant.Value);
    }
}
