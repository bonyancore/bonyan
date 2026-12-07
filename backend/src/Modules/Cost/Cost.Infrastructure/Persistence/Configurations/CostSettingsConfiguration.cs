using Construction.Cost.Core.Domain.Periods;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

/// <summary>Per-tenant cost settings; one row per tenant.</summary>
internal sealed class CostSettingsConfiguration : IEntityTypeConfiguration<CostSettings>
{
    public void Configure(EntityTypeBuilder<CostSettings> b)
    {
        b.ToTable("cost_settings", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();

        b.Property(x => x.LatePostingPolicy)
            .HasConversion(
                policy => policy.ToWireName(),
                value => LatePostingPolicyNames.Parse(value))
            .HasMaxLength(20)
            .IsRequired();

        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("UpdatedBy");

        b.HasIndex(x => x.TenantId)
            .IsUnique()
            .HasDatabaseName("ux_cost_settings_tenant");

        b.ToTable(t => t.HasCheckConstraint(
            "ck_cost_settings_late_policy",
            "late_posting_policy IN ('roll_forward','suspend')"));
    }
}
