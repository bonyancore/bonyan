using Construction.Contracts.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Contracts.Infrastructure.Persistence.Configurations;

internal sealed class GuaranteeConfiguration : IEntityTypeConfiguration<Guarantee>
{
    public void Configure(EntityTypeBuilder<Guarantee> builder)
    {
        builder.ToTable("guarantees", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_guarantees_type",
                "guarantee_type IN ('performance','advance_payment','retention_bond','other')");
            t.HasCheckConstraint(
                "ck_guarantees_status",
                "status IN ('active','expiring','renewed','expired','released','called')");
            t.HasCheckConstraint(
                "ck_guarantees_amounts",
                "amount > 0 AND current_amount >= 0 AND current_amount <= amount");
            t.HasCheckConstraint(
                "ck_guarantees_dates",
                "expiry_date > issue_date");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.GuaranteeNumber).HasColumnName("guarantee_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.GuaranteeType)
            .HasColumnName("guarantee_type")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseGuaranteeType(s))
            .IsRequired();
        builder.Property(x => x.BankPartyId).HasColumnName("bank_party_id").IsRequired();
        builder.Property(x => x.BankRef).HasColumnName("bank_ref").HasMaxLength(128).IsRequired();
        builder.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.IssueDate).HasColumnName("issue_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.ExpiryDate).HasColumnName("expiry_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(24)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseGuaranteeStatus(s))
            .IsRequired();
        builder.Property(x => x.ReducesWithAdvance).HasColumnName("reduces_with_advance").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.CurrentAmount).HasColumnName("current_amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.RenewedFromId).HasColumnName("renewed_from_id").IsRequired(false);
        builder.Property(x => x.ReleaseDate).HasColumnName("release_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.AlertSent30).HasColumnName("alert_sent_30").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.AlertSent7).HasColumnName("alert_sent_7").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.FileId).HasColumnName("file_id").IsRequired(false);
        builder.Property(x => x.ActionReason).HasColumnName("action_reason").HasMaxLength(500).IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasOne<ClientContract>()
            .WithMany()
            .HasForeignKey(x => x.ContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Guarantee>()
            .WithMany()
            .HasForeignKey(x => x.RenewedFromId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.GuaranteeNumber })
            .IsUnique()
            .HasDatabaseName("uq_guarantees_guarantee_number");

        builder.HasIndex(x => new { x.TenantId, x.ExpiryDate })
            .HasFilter("status IN ('active','expiring')")
            .HasDatabaseName("ix_guarantees_active_expiry");

        builder.HasIndex(x => new { x.TenantId, x.ContractId })
            .HasDatabaseName("ix_guarantees_contract_id");
    }
}

