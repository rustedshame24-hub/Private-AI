using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>
/// The columns that say whose a row is, the same in every table that has them. Without a database default: a row whose
/// owner was forgotten is refused.
/// </summary>
internal static class OwnershipColumns
{
    public static PropertyBuilder<UserId> IsOwner(this PropertyBuilder<UserId> property) =>
        property.HasColumnName("owner_id").HasConversion(id => id.Value, value => new UserId(value)).IsRequired();

    public static PropertyBuilder<TenantId> IsTenant(this PropertyBuilder<TenantId> property) =>
        property.HasColumnName("tenant_id").HasConversion(id => id.Value, value => new TenantId(value)).IsRequired();
}
