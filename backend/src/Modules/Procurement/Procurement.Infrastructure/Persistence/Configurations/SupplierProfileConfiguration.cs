using Construction.Procurement.Core.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class SupplierProfileConfiguration : IEntityTypeConfiguration<SupplierProfile>
{
    public void Configure(EntityTypeBuilder<SupplierProfile> builder)
    {
        builder.ToTable("supplier_profiles", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint(
                "ck_supplier_profiles_status",
                "status IN ('candidate', 'approved', 'on_hold', 'blocked')");
            table.HasCheckConstraint(
                "ck_supplier_profiles_status_before_core_block",
                "status_before_core_block IS NULL OR status_before_core_block IN ('candidate', 'approved')");
            table.HasCheckConstraint(
                "ck_supplier_profiles_profile_values",
                "(credit_days IS NULL OR credit_days >= 0) AND " +
                "(credit_limit_amount IS NULL OR credit_limit_amount >= 0) AND " +
                "(lead_time_days_typical IS NULL OR lead_time_days_typical >= 0)");
        });

        builder.HasKey(profile => new { profile.TenantId, profile.PartyId });
        builder.Property(profile => profile.TenantId).IsRequired();
        builder.Property(profile => profile.PartyId).ValueGeneratedNever();
        builder.Property(profile => profile.PartyNo).HasMaxLength(50).IsRequired();
        builder.Property(profile => profile.NameAr);
        builder.Property(profile => profile.NameEn);
        builder.Property(profile => profile.PartyKind).HasMaxLength(32).IsRequired();
        builder.Property(profile => profile.CoreStatus).HasMaxLength(32).IsRequired();
        builder.Property(profile => profile.Status)
            .HasConversion(new EnumToSnakeCaseConverter<SupplierProfileStatus>())
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(profile => profile.StatusBeforeCoreBlock)
            .HasConversion(new NullableEnumToSnakeCaseConverter<SupplierProfileStatus>())
            .HasMaxLength(32);
        builder.Property(profile => profile.StatusReason);
        builder.Property(profile => profile.PaymentTermsCode).HasMaxLength(64);
        builder.Property(profile => profile.CreditDays);
        builder.Property(profile => profile.CreditLimitAmount).HasPrecision(18, 4);
        builder.Property(profile => profile.DeliversToSites).HasDefaultValue(false).IsRequired();
        builder.Property(profile => profile.LeadTimeDaysTypical);
        builder.Property(profile => profile.TaxRegistrationCheckedOn);
        builder.Property(profile => profile.BlockedAt);
        builder.Property(profile => profile.BlockedBy);
        builder.Property(profile => profile.Notes);
        builder.Property(profile => profile.CreatedAt).IsRequired();
        builder.Property(profile => profile.CreatedBy);
        builder.Property(profile => profile.UpdatedAt).IsRequired();
        builder.Property(profile => profile.UpdatedBy);
        builder.HasIndex(profile => new { profile.TenantId, profile.Status, profile.PartyNo })
            .HasDatabaseName("ix_supplier_profiles_tenant_status_party_no");
        builder.HasIndex(profile => new { profile.TenantId, profile.NameAr })
            .HasDatabaseName("ix_supplier_profiles_tenant_name_ar");
    }
}
