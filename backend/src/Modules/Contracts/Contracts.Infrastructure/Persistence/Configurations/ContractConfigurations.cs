using Construction.Contracts.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Contracts.Infrastructure.Persistence.Configurations;

internal sealed class ClientContractConfiguration : IEntityTypeConfiguration<ClientContract>
{
    public void Configure(EntityTypeBuilder<ClientContract> builder)
    {
        builder.ToTable("contracts", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_contracts_type",
                "contract_type IN ('measure','lump_sum','cost_plus','design_build')");
            t.HasCheckConstraint(
                "ck_contracts_status",
                "status IN ('draft','signed','active','suspended','completed','terminated','closed')");
            t.HasCheckConstraint(
                "ck_contracts_value_non_negative",
                "original_contract_value >= 0 AND current_contract_value >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.ContractNumber).HasColumnName("contract_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.ClientPartyId).HasColumnName("client_party_id").IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(250).IsRequired();

        builder.Property(x => x.ContractType)
            .HasColumnName("contract_type")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseContractTypeOrDefault(s))
            .IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseContractStatusOrDefault(s))
            .IsRequired();

        builder.Property(x => x.CurrentVersionId).HasColumnName("current_version_id").IsRequired(false);
        builder.Property(x => x.ExternalRef).HasColumnName("external_ref").HasMaxLength(128).IsRequired(false);
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.SignedDate).HasColumnName("signed_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.ClosedDate).HasColumnName("closed_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.OriginalContractValue).HasColumnName("original_contract_value").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CurrentContractValue).HasColumnName("current_contract_value").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.ImportBatchId).HasColumnName("import_batch_id").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasMany(x => x.Versions)
            .WithOne()
            .HasForeignKey(v => v.ContractId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.BoqItems)
            .WithOne()
            .HasForeignKey(b => b.ContractId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Versions).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(x => x.BoqItems).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.TenantId, x.ContractNumber })
            .IsUnique()
            .HasDatabaseName("uq_contracts_contract_number");

        builder.HasIndex(x => new { x.TenantId, x.ProjectId })
            .IsUnique()
            .HasFilter("status = 'draft'")
            .HasDatabaseName("uq_contracts_one_open_draft_per_project");

        builder.HasIndex(x => new { x.TenantId, x.ProjectId, x.Status })
            .HasDatabaseName("ix_contracts_project_status");

        builder.HasIndex(x => new { x.TenantId, x.Status })
            .HasFilter("status IN ('signed','active')")
            .HasDatabaseName("ix_contracts_active_status");

        builder.HasIndex(x => new { x.TenantId, x.CreatedAt, x.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_contracts_created_at_id");
    }
}

internal sealed class ContractVersionConfiguration : IEntityTypeConfiguration<ContractVersion>
{
    public void Configure(EntityTypeBuilder<ContractVersion> builder)
    {
        builder.ToTable("contract_versions", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_contract_versions_status", "status IN ('draft','signed')");
            t.HasCheckConstraint("ck_contract_versions_dates", "completion_date >= start_date");
            t.HasCheckConstraint("ck_contract_versions_value_non_negative", "contract_value >= 0");
            t.HasCheckConstraint(
                "ck_contract_versions_pcts",
                "advance_pct >= 0 AND advance_pct <= 100 AND advance_recovery_pct >= 0 AND advance_recovery_pct <= 100 AND retention_pct >= 0 AND retention_pct <= 100 AND vat_rate_pct >= 0 AND vat_rate_pct <= 100");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.Version).HasColumnName("version").IsRequired();
        builder.Property(x => x.SupersedesId).HasColumnName("supersedes_id").IsRequired(false);
        builder.Property(x => x.IsCurrent).HasColumnName("is_current").IsRequired();
        builder.Property(x => x.ChangeReason).HasColumnName("change_reason").HasMaxLength(500).IsRequired(false);
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
        builder.Property(x => x.ContractValue).HasColumnName("contract_value").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.StartDate).HasColumnName("start_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.CompletionDate).HasColumnName("completion_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.DefectsLiabilityMonths).HasColumnName("defects_liability_months").IsRequired();
        builder.Property(x => x.PaymentTermsDays).HasColumnName("payment_terms_days").IsRequired();
        builder.Property(x => x.ApplicationCycleDay).HasColumnName("application_cycle_day").IsRequired(false);
        builder.Property(x => x.AdvancePct).HasColumnName("advance_pct").HasPrecision(7, 2).IsRequired();
        builder.Property(x => x.AdvanceRecoveryPct).HasColumnName("advance_recovery_pct").HasPrecision(7, 2).IsRequired();
        builder.Property(x => x.RetentionPct).HasColumnName("retention_pct").HasPrecision(7, 2).IsRequired();
        builder.Property(x => x.RetentionCapPct).HasColumnName("retention_cap_pct").HasPrecision(7, 2).IsRequired(false);
        builder.Property(x => x.VatTaxCodeId).HasColumnName("vat_tax_code_id").IsRequired();
        builder.Property(x => x.VatRatePct).HasColumnName("vat_rate_pct").HasPrecision(7, 2).IsRequired();
        builder.Property(x => x.CertificateRoundingScale).HasColumnName("certificate_rounding_scale").IsRequired();
        builder.Property(x => x.LatePenaltyPctPerWeek).HasColumnName("late_penalty_pct_per_week").HasPrecision(7, 2).IsRequired(false);
        builder.Property(x => x.LatePenaltyCapPct).HasColumnName("late_penalty_cap_pct").HasPrecision(7, 2).IsRequired(false);
        builder.Property(x => x.VoCumulativeAlertPct).HasColumnName("vo_cumulative_alert_pct").HasPrecision(7, 2).IsRequired();
        builder.Property(x => x.SignedAt).HasColumnName("signed_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.SignedBy).HasColumnName("signed_by").IsRequired(false);
        builder.Property(x => x.TermsJson).HasColumnName("terms_json").HasColumnType("jsonb").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasOne<ContractVersion>()
            .WithMany()
            .HasForeignKey(x => x.SupersedesId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.RetentionReleaseRules)
            .WithOne()
            .HasForeignKey(r => r.ContractVersionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.RetentionReleaseRules).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.Version })
            .IsUnique()
            .HasDatabaseName("uq_contract_versions_version");

        builder.HasIndex(x => new { x.TenantId, x.ContractId })
            .IsUnique()
            .HasFilter("is_current = true")
            .HasDatabaseName("uq_contract_versions_one_current");
    }
}

internal sealed class BoqItemConfiguration : IEntityTypeConfiguration<BoqItem>
{
    public void Configure(EntityTypeBuilder<BoqItem> builder)
    {
        builder.ToTable("boq_items", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_boq_items_kind",
                "kind IN ('group','item','provisional','daywork')");
            t.HasCheckConstraint(
                "ck_boq_items_non_negative",
                "original_qty >= 0 AND current_qty >= 0 AND original_rate >= 0 AND current_rate >= 0");
            t.HasCheckConstraint(
                "ck_boq_items_group_zero_amounts",
                "kind <> 'group' OR (original_qty = 0 AND current_qty = 0 AND original_rate = 0 AND current_rate = 0 AND original_amount = 0 AND current_amount = 0)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.ParentId).HasColumnName("parent_id").IsRequired(false);
        builder.Property(x => x.ItemNo).HasColumnName("item_no").HasMaxLength(64).IsRequired();

        builder.Property(x => x.Kind)
            .HasColumnName("kind")
            .HasMaxLength(16)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseBoqItemKind(s))
            .IsRequired();

        builder.Property(x => x.DescriptionAr).HasColumnName("description_ar").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.DescriptionEn).HasColumnName("description_en").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.UnitCode).HasColumnName("unit_code").HasMaxLength(32).IsRequired(false);
        builder.Property(x => x.OriginalQty).HasColumnName("original_qty").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CurrentQty).HasColumnName("current_qty").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.OriginalRate).HasColumnName("original_rate").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CurrentRate).HasColumnName("current_rate").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.OriginalAmount).HasColumnName("original_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CurrentAmount).HasColumnName("current_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.WorkPackageId).HasColumnName("work_package_id").IsRequired(false);
        builder.Property(x => x.CostCodeId).HasColumnName("cost_code_id").IsRequired(false);
        builder.Property(x => x.SortOrder).HasColumnName("sort_order").IsRequired();
        builder.Property(x => x.OriginVariationId).HasColumnName("origin_variation_id").IsRequired(false);
        builder.Property(x => x.ImportBatchId).HasColumnName("import_batch_id").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);
        builder.Property(x => x.IsDeleted).HasColumnName("is_deleted").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.DeletedBy).HasColumnName("deleted_by").IsRequired(false);

        builder.HasQueryFilter(x => !x.IsDeleted);

        builder.HasOne<BoqItem>()
            .WithMany()
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.ItemNo })
            .IsUnique()
            .HasFilter("is_deleted = false")
            .HasDatabaseName("uq_boq_items_item_no");

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.ParentId })
            .HasDatabaseName("ix_boq_items_parent");

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.SortOrder })
            .HasDatabaseName("ix_boq_items_sort_order");

        builder.HasIndex(x => new { x.TenantId, x.WorkPackageId })
            .HasDatabaseName("ix_boq_items_work_package");
    }
}
