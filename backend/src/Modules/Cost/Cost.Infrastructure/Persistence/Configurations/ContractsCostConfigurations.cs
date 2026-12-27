using Construction.Cost.Core.Domain.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

internal sealed class ContractValueConfiguration : IEntityTypeConfiguration<CostContractValue>
{
    public void Configure(EntityTypeBuilder<CostContractValue> b)
    {
        b.ToTable("contract_values", CostDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_contract_values_values_non_negative",
                "contract_value >= 0 AND boq_total >= 0");
            t.HasCheckConstraint("ck_contract_values_pcts",
                "retention_pct >= 0 AND retention_pct <= 100 AND advance_pct >= 0 AND advance_pct <= 100 " +
                "AND advance_recovery_pct >= 0 AND advance_recovery_pct <= 100 " +
                "AND vat_rate_pct >= 0 AND vat_rate_pct <= 100");
            t.HasCheckConstraint("ck_contract_values_dates", "completion_date >= start_date");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ContractId).IsRequired();
        b.Property(x => x.ContractVersionId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.ClientPartyId).IsRequired();
        b.Property(x => x.ContractNumber).HasMaxLength(64).IsRequired();
        b.Property(x => x.ContractType).HasMaxLength(32).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.ContractValue).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.BoqTotal).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.RetentionPct).HasColumnType("numeric(7,4)").IsRequired();
        b.Property(x => x.AdvancePct).HasColumnType("numeric(7,4)").IsRequired();
        b.Property(x => x.AdvanceRecoveryPct).HasColumnType("numeric(7,4)").IsRequired();
        b.Property(x => x.VatRatePct).HasColumnType("numeric(7,4)").IsRequired();
        b.Property(x => x.PaymentTermsDays).IsRequired();
        b.Property(x => x.StartDate).HasColumnType("date").IsRequired();
        b.Property(x => x.CompletionDate).HasColumnType("date").IsRequired();
        b.Property(x => x.SignedDate).HasColumnType("date").IsRequired();
        b.Property(x => x.SourceEventId).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();

        b.HasIndex(x => new { x.TenantId, x.ContractId })
            .IsUnique()
            .HasDatabaseName("ux_contract_values_tenant_contract");

        b.HasIndex(x => new { x.TenantId, x.ProjectId })
            .HasDatabaseName("ix_contract_values_tenant_project");
    }
}

internal sealed class BudgetRevisionProposalConfiguration : IEntityTypeConfiguration<CostBudgetRevisionProposal>
{
    public void Configure(EntityTypeBuilder<CostBudgetRevisionProposal> b)
    {
        b.ToTable("budget_revision_proposals", CostDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_budget_revision_proposals_status", "status IN ('pending')");
            t.HasCheckConstraint("ck_budget_revision_proposals_type",
                "variation_type IN ('addition','omission','substitution')");
            t.HasCheckConstraint("ck_budget_revision_proposals_sign",
                "(variation_type = 'addition' AND approved_amount > 0) " +
                "OR (variation_type = 'omission' AND approved_amount < 0) " +
                "OR variation_type = 'substitution'");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.BudgetId).IsRequired();
        b.Property(x => x.ContractId).IsRequired();
        b.Property(x => x.VariationOrderId).IsRequired();
        b.Property(x => x.VariationNumber).HasMaxLength(64).IsRequired();
        b.Property(x => x.VariationType).HasMaxLength(32).IsRequired();
        b.Property(x => x.ApprovedAmount).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.TimeImpactDays);
        b.Property(x => x.BoqItemId);
        b.Property(x => x.ApprovedBy).IsRequired();
        b.Property(x => x.ApprovedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.SourceEventId).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();

        b.HasIndex(x => new { x.TenantId, x.VariationOrderId })
            .IsUnique()
            .HasDatabaseName("ux_budget_revision_proposals_tenant_variation");

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.Status })
            .HasDatabaseName("ix_budget_revision_proposals_tenant_project_status");
    }
}

internal sealed class RevenueCertificationConfiguration : IEntityTypeConfiguration<CostRevenueCertification>
{
    public void Configure(EntityTypeBuilder<CostRevenueCertification> b)
    {
        b.ToTable("revenue_certifications", CostDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_revenue_certifications_gross_non_negative", "certified_gross >= 0");
            t.HasCheckConstraint("ck_revenue_certifications_deductions_non_negative",
                "certified_retention >= 0 AND certified_advance_recovery >= 0 AND certified_vat >= 0");
            t.HasCheckConstraint("ck_revenue_certifications_payable",
                "certified_payable = certified_net + certified_vat");
            t.HasCheckConstraint("ck_revenue_certifications_net_bound",
                "certified_net <= certified_gross - certified_retention - certified_advance_recovery");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.ContractId).IsRequired();
        b.Property(x => x.ApplicationId).IsRequired();
        b.Property(x => x.CertificateId).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.CertifiedGross).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.CertifiedRetention).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.CertifiedAdvanceRecovery).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.CertifiedNet).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.CertifiedVat).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.CertifiedPayable).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.CertifiedDate).HasColumnType("date").IsRequired();
        b.Property(x => x.DueDate).HasColumnType("date").IsRequired();
        b.Property(x => x.PeriodId);
        b.Property(x => x.OriginalPostingDate).HasColumnType("date");
        b.Property(x => x.IsLatePosting).IsRequired();
        b.Property(x => x.IsSuspended).IsRequired();
        b.Property(x => x.SourceEventId).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();

        b.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(l => l.CertificationId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.HasIndex(x => new { x.TenantId, x.ApplicationId })
            .IsUnique()
            .HasDatabaseName("ux_revenue_certifications_tenant_application");

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.CertifiedDate })
            .HasDatabaseName("ix_revenue_certifications_tenant_project_date");

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.PeriodId })
            .HasDatabaseName("ix_revenue_certifications_tenant_project_period");
    }
}

internal sealed class RevenueCertificationLineConfiguration : IEntityTypeConfiguration<CostRevenueCertificationLine>
{
    public void Configure(EntityTypeBuilder<CostRevenueCertificationLine> b)
    {
        b.ToTable("revenue_certification_lines", CostDbContext.Schema, t =>
            t.HasCheckConstraint("ck_revenue_certification_lines_amount_positive", "gross_amount > 0"));

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.CertificationId).IsRequired();
        b.Property(x => x.WorkPackageId);
        b.Property(x => x.GrossAmount).HasColumnType("numeric(18,4)").IsRequired();

        b.HasIndex(x => new { x.TenantId, x.CertificationId })
            .HasDatabaseName("ix_revenue_certification_lines_tenant_certification");

        b.HasIndex(x => new { x.TenantId, x.CertificationId, x.WorkPackageId })
            .IsUnique()
            .HasFilter("work_package_id IS NOT NULL")
            .HasDatabaseName("ux_revenue_certification_lines_tenant_application_wp");
    }
}
