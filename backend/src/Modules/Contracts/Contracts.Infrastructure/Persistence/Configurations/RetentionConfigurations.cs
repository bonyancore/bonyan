using Construction.Contracts.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Contracts.Infrastructure.Persistence.Configurations;

internal sealed class ContractRetentionReleaseRuleConfiguration : IEntityTypeConfiguration<ContractRetentionReleaseRule>
{
    public void Configure(EntityTypeBuilder<ContractRetentionReleaseRule> builder)
    {
        builder.ToTable("contract_retention_release_rules", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_retention_release_rules_stage",
                "stage IN ('preliminary_handover','final_handover','after_dlp')");
            t.HasCheckConstraint(
                "ck_retention_release_rules_pct",
                "release_pct_of_held > 0 AND release_pct_of_held <= 100");
            t.HasCheckConstraint(
                "ck_retention_release_rules_dlp_months",
                "(stage = 'after_dlp' AND dlp_months_after IS NOT NULL AND dlp_months_after > 0) OR (stage <> 'after_dlp' AND dlp_months_after IS NULL)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ContractVersionId).HasColumnName("contract_version_id").IsRequired();
        builder.Property(x => x.Stage)
            .HasColumnName("stage")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseRetentionReleaseStage(s))
            .IsRequired();
        builder.Property(x => x.ReleasePctOfHeld).HasColumnName("release_pct_of_held").HasPrecision(7, 4).IsRequired();
        builder.Property(x => x.RequiresNoOpenCriticalPunch).HasColumnName("requires_no_open_critical_punch").HasDefaultValue(true).IsRequired();
        builder.Property(x => x.DlpMonthsAfter).HasColumnName("dlp_months_after").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasIndex(x => new { x.TenantId, x.ContractVersionId, x.Stage })
            .IsUnique()
            .HasDatabaseName("uq_contract_retention_release_rules_version_stage");
    }
}

internal sealed class RetentionLedgerEntryConfiguration : IEntityTypeConfiguration<RetentionLedgerEntry>
{
    public void Configure(EntityTypeBuilder<RetentionLedgerEntry> builder)
    {
        builder.ToTable("retention_ledger", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_retention_ledger_entry_type",
                "entry_type IN ('held','released','reversal')");
            t.HasCheckConstraint(
                "ck_retention_ledger_amount_positive",
                "amount > 0");
            t.HasCheckConstraint(
                "ck_retention_ledger_balance_non_negative",
                "balance_after >= 0");
            t.HasCheckConstraint(
                "ck_retention_ledger_source_links",
                "(entry_type <> 'held' OR application_id IS NOT NULL) AND (entry_type <> 'released' OR release_id IS NOT NULL) AND (entry_type <> 'reversal' OR reverses_entry_id IS NOT NULL)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.EntryType)
            .HasColumnName("entry_type")
            .HasMaxLength(24)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseRetentionLedgerEntryType(s))
            .IsRequired();
        builder.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.BalanceAfter).HasColumnName("balance_after").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.ApplicationId).HasColumnName("application_id").IsRequired(false);
        builder.Property(x => x.ReleaseId).HasColumnName("release_id").IsRequired(false);
        builder.Property(x => x.EntryDate).HasColumnName("entry_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.ReversesEntryId).HasColumnName("reverses_entry_id").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);

        builder.HasOne<ClientContract>()
            .WithMany()
            .HasForeignKey(x => x.ContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RetentionLedgerEntry>()
            .WithMany()
            .HasForeignKey(x => x.ReversesEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.EntryDate, x.Id })
            .HasDatabaseName("ix_retention_ledger_contract_entry_date");

        builder.HasIndex(x => new { x.TenantId, x.ApplicationId })
            .IsUnique()
            .HasFilter("entry_type = 'held' AND application_id IS NOT NULL")
            .HasDatabaseName("uq_retention_ledger_held_application");

        builder.HasIndex(x => new { x.TenantId, x.ReleaseId })
            .IsUnique()
            .HasFilter("entry_type = 'released' AND release_id IS NOT NULL")
            .HasDatabaseName("uq_retention_ledger_released_release");

        builder.HasIndex(x => new { x.TenantId, x.ReversesEntryId })
            .IsUnique()
            .HasFilter("reverses_entry_id IS NOT NULL")
            .HasDatabaseName("uq_retention_ledger_reverses_entry");
    }
}

internal sealed class RetentionReleaseConfiguration : IEntityTypeConfiguration<RetentionRelease>
{
    public void Configure(EntityTypeBuilder<RetentionRelease> builder)
    {
        builder.ToTable("retention_releases", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_retention_releases_stage",
                "stage IN ('preliminary_handover','final_handover','after_dlp')");
            t.HasCheckConstraint(
                "ck_retention_releases_status",
                "status IN ('requested','approved','invoiced','collected','rejected','cancelled')");
            t.HasCheckConstraint(
                "ck_retention_releases_amounts",
                "requested_amount > 0 AND (approved_amount IS NULL OR (approved_amount > 0 AND approved_amount <= requested_amount))");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.ReleaseNumber).HasColumnName("release_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Stage)
            .HasColumnName("stage")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseRetentionReleaseStage(s))
            .IsRequired();
        builder.Property(x => x.RequestedAmount).HasColumnName("requested_amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.ApprovedAmount).HasColumnName("approved_amount").HasPrecision(18, 4).IsRequired(false);
        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(24)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseRetentionReleaseStatus(s))
            .IsRequired();
        builder.Property(x => x.GateSnapshotJson).HasColumnName("gate_snapshot").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ExpectedReceiptDate).HasColumnName("expected_receipt_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.ApprovalInstanceId).HasColumnName("approval_instance_id").IsRequired(false);
        builder.Property(x => x.RequestedBy).HasColumnName("requested_by").IsRequired();
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.DecidedBy).HasColumnName("decided_by").IsRequired(false);
        builder.Property(x => x.DecidedAt).HasColumnName("decided_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.DecisionReason).HasColumnName("decision_reason").HasMaxLength(500).IsRequired(false);
        builder.Property(x => x.Note).HasColumnName("note").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasOne<ClientContract>()
            .WithMany()
            .HasForeignKey(x => x.ContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.ReleaseNumber })
            .IsUnique()
            .HasDatabaseName("uq_retention_releases_release_number");

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.Stage })
            .IsUnique()
            .HasFilter("status IN ('requested','approved','invoiced','collected')")
            .HasDatabaseName("uq_retention_releases_active_stage");
    }
}

internal sealed class CloseoutGateFactConfiguration : IEntityTypeConfiguration<CloseoutGateFact>
{
    public void Configure(EntityTypeBuilder<CloseoutGateFact> builder)
    {
        builder.ToTable("closeout_gate_facts", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_closeout_gate_facts_handover_type",
                "handover_type IN ('preliminary','final')");
            t.HasCheckConstraint(
                "ck_closeout_gate_facts_punch_counts",
                "open_critical_punch_count >= 0 AND open_punch_count >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.HandoverType)
            .HasColumnName("handover_type")
            .HasMaxLength(24)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseCloseoutHandoverType(s))
            .IsRequired();
        builder.Property(x => x.HandoverPackageId).HasColumnName("handover_package_id").IsRequired(false);
        builder.Property(x => x.HandoverCompletedOn).HasColumnName("handover_completed_on").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.OpenCriticalPunchCount).HasColumnName("open_critical_punch_count").HasDefaultValue(0).IsRequired();
        builder.Property(x => x.OpenPunchCount).HasColumnName("open_punch_count").HasDefaultValue(0).IsRequired();
        builder.Property(x => x.AsOf).HasColumnName("as_of").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.LastEventId).HasColumnName("last_event_id").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ProjectId, x.HandoverType })
            .IsUnique()
            .HasDatabaseName("uq_closeout_gate_facts_project_handover");
    }
}
