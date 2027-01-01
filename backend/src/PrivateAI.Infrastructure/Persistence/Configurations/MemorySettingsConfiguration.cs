using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="MemorySettings"/> to the <c>memory_settings</c> table: one row per user who ever changed them.</summary>
internal sealed class MemorySettingsConfiguration : IEntityTypeConfiguration<MemorySettings>
{
    public void Configure(EntityTypeBuilder<MemorySettings> builder)
    {
        builder.ToTable("memory_settings");

        builder.HasKey(settings => new { settings.TenantId, settings.OwnerId });
        builder.Property(settings => settings.TenantId).IsTenant();
        builder.Property(settings => settings.OwnerId).IsOwner();
        builder.Property(settings => settings.IsOn).HasColumnName("is_on");
        builder.Property(settings => settings.ChangedAt).HasColumnName("changed_at");
    }
}
