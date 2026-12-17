using Construction.Contracts.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Contracts.Infrastructure.Persistence.Configurations;

internal sealed class ExecutedQuantityFactConfiguration : IEntityTypeConfiguration<ExecutedQuantityFact>
{
    public void Configure(EntityTypeBuilder<ExecutedQuantityFact> builder)
    {
        builder.ToTable("executed_quantity_facts", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_exec_qty_facts_version_positive", "version > 0");
            t.HasCheckConstraint("ck_exec_qty_facts_verified_only", "is_verified = true");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.WorkPackageId).HasColumnName("work_package_id").IsRequired();
        builder.Property(x => x.ActivityId).HasColumnName("activity_id").IsRequired(false);
        builder.Property(x => x.ProgressRecordId).HasColumnName("progress_record_id").IsRequired();
        builder.Property(x => x.Version).HasColumnName("version").IsRequired();
        builder.Property(x => x.ExecutedQty).HasColumnName("executed_qty").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.UnitCode).HasColumnName("unit_code").HasMaxLength(32).IsRequired();
        builder.Property(x => x.ProgressPct).HasColumnName("progress_pct").HasPrecision(7, 4).IsRequired(false);
        builder.Property(x => x.IsVerified).HasColumnName("is_verified").IsRequired();
        builder.Property(x => x.VerifiedBy).HasColumnName("verified_by").IsRequired(false);
        builder.Property(x => x.VerifiedAt).HasColumnName("verified_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.RecordedOn).HasColumnName("recorded_on").HasColumnType("date").IsRequired();
        builder.Property(x => x.EventId).HasColumnName("event_id").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ProgressRecordId, x.Version })
            .IsUnique()
            .HasDatabaseName("uq_exec_qty_facts_record_version");

        builder.HasIndex(x => new { x.TenantId, x.ProjectId, x.WorkPackageId, x.RecordedOn })
            .HasDatabaseName("ix_exec_qty_facts_project_wp_date");
    }
}

internal sealed class MeasurementSheetConfiguration : IEntityTypeConfiguration<MeasurementSheet>
{
    public void Configure(EntityTypeBuilder<MeasurementSheet> builder)
    {
        builder.ToTable("measurement_sheets", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_ms_status", "status IN ('draft','verified','locked')");
            t.HasCheckConstraint("ck_ms_period_no_positive", "period_no > 0");
            t.HasCheckConstraint("ck_ms_period_dates", "period_end >= period_start");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.SheetNumber).HasColumnName("sheet_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.PeriodNo).HasColumnName("period_no").IsRequired();
        builder.Property(x => x.PeriodStart).HasColumnName("period_start").HasColumnType("date").IsRequired();
        builder.Property(x => x.PeriodEnd).HasColumnName("period_end").HasColumnType("date").IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseMeasurementStatus(s))
            .IsRequired();

        builder.Property(x => x.VerifiedBy).HasColumnName("verified_by").IsRequired(false);
        builder.Property(x => x.VerifiedAt).HasColumnName("verified_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.LockedByApplicationId).HasColumnName("locked_by_application_id").IsRequired(false);
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken().IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasOne<ClientContract>()
            .WithMany()
            .HasForeignKey(x => x.ContractId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(l => l.SheetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.SheetNumber })
            .IsUnique()
            .HasDatabaseName("uq_ms_contract_sheet_number");

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.PeriodNo })
            .IsUnique()
            .HasDatabaseName("uq_ms_contract_period_no");
    }
}

internal sealed class MeasurementLineConfiguration : IEntityTypeConfiguration<MeasurementLine>
{
    public void Configure(EntityTypeBuilder<MeasurementLine> builder)
    {
        builder.ToTable("measurement_lines", ContractsDbContext.Schema);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever().IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.SheetId).HasColumnName("sheet_id").IsRequired();
        builder.Property(x => x.BoqItemId).HasColumnName("boq_item_id").IsRequired();
        builder.Property(x => x.PreviousQty).HasColumnName("previous_qty").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.CurrentQty).HasColumnName("current_qty").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.CumulativeQty).HasColumnName("cumulative_qty").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.UnitCode).HasColumnName("unit_code").HasMaxLength(32).IsRequired();
        builder.Property(x => x.SuggestedQty).HasColumnName("suggested_qty").HasPrecision(18, 4).IsRequired(false);
        builder.Property(x => x.SourceFactIds).HasColumnName("source_fact_ids").HasColumnType("uuid[]").IsRequired(false);
        builder.Property(x => x.IsCorrection).HasColumnName("is_correction").IsRequired();
        builder.Property(x => x.CorrectionReason).HasColumnName("correction_reason").HasMaxLength(500).IsRequired(false);
        builder.Property(x => x.IsVerified).HasColumnName("is_verified").IsRequired();
        builder.Property(x => x.OverBoq).HasColumnName("over_boq").IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken().IsRequired();

        builder.HasOne<BoqItem>()
            .WithMany()
            .HasForeignKey(x => x.BoqItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.SheetId, x.BoqItemId })
            .IsUnique()
            .HasDatabaseName("uq_measurement_lines_sheet_boq");
    }
}

internal sealed class PaymentApplicationConfiguration : IEntityTypeConfiguration<PaymentApplication>
{
    public void Configure(EntityTypeBuilder<PaymentApplication> builder)
    {
        builder.ToTable("payment_applications", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_pa_status",
                "status IN ('draft','pending_review','reviewed','submitted','returned','certified','invoiced','partially_collected','collected','cancelled')");
            t.HasCheckConstraint("ck_pa_period_no_positive", "period_no > 0");
            t.HasCheckConstraint("ck_pa_revision_no_non_negative", "revision_no >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.ApplicationNumber).HasColumnName("application_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.RevisionNo).HasColumnName("revision_no").IsRequired();
        builder.Property(x => x.PeriodNo).HasColumnName("period_no").IsRequired();
        builder.Property(x => x.MeasurementSheetId).HasColumnName("measurement_sheet_id").IsRequired();
        builder.Property(x => x.PeriodStart).HasColumnName("period_start").HasColumnType("date").IsRequired();
        builder.Property(x => x.PeriodEnd).HasColumnName("period_end").HasColumnType("date").IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseApplicationStatus(s))
            .IsRequired();

        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();

        builder.Property(x => x.PeriodWorkTotal).HasColumnName("period_work_total").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.VariationTotal).HasColumnName("variation_total").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.GrossAmount).HasColumnName("gross_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.AdvanceRecoveryAmount).HasColumnName("advance_recovery_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.RetentionAmount).HasColumnName("retention_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.DeductionsTotal).HasColumnName("deductions_total").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.NetAmount).HasColumnName("net_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.VatRatePct).HasColumnName("vat_rate_pct").HasPrecision(7, 4).IsRequired();
        builder.Property(x => x.VatAmount).HasColumnName("vat_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.PayableAmount).HasColumnName("payable_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CumulativeWorkToDate).HasColumnName("cumulative_work_to_date").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.PreviousCertifiedGross).HasColumnName("previous_certified_gross").HasPrecision(19, 4).IsRequired();

        builder.Property(x => x.CalcFormulaVersion).HasColumnName("calc_formula_version").HasMaxLength(32).IsRequired();
        builder.Property(x => x.CalcInputsJson).HasColumnName("calc_inputs_json").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.CalcAt).HasColumnName("calc_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.Property(x => x.PreparedBy).HasColumnName("prepared_by").IsRequired();
        builder.Property(x => x.ReviewedBy).HasColumnName("reviewed_by").IsRequired(false);
        builder.Property(x => x.ReviewedAt).HasColumnName("reviewed_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.SubmittedBy).HasColumnName("submitted_by").IsRequired(false);
        builder.Property(x => x.SubmissionChannel).HasColumnName("submission_channel").HasMaxLength(32).IsRequired(false);
        builder.Property(x => x.ExpectedCertificationDate).HasColumnName("expected_certification_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.ReturnedReason).HasColumnName("returned_reason").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.ApprovalInstanceId).HasColumnName("approval_instance_id").IsRequired(false);
        builder.Property(x => x.IsOverBoqAcknowledged).HasColumnName("is_over_boq_acknowledged").IsRequired();
        builder.Property(x => x.SupersedesId).HasColumnName("supersedes_id").IsRequired(false);
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken().IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasOne<ClientContract>()
            .WithMany()
            .HasForeignKey(x => x.ContractId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<MeasurementSheet>()
            .WithMany()
            .HasForeignKey(x => x.MeasurementSheetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Certificate)
            .WithOne()
            .HasForeignKey<Certificate>(c => c.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(l => l.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Deductions)
            .WithOne()
            .HasForeignKey(d => d.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(x => x.Deductions).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.ApplicationNumber, x.RevisionNo })
            .IsUnique()
            .HasDatabaseName("uq_pa_contract_number_revision");

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.PeriodNo, x.RevisionNo })
            .IsUnique()
            .HasFilter("status <> 'cancelled'")
            .HasDatabaseName("uq_pa_contract_period_revision");

        builder.HasIndex(x => new { x.TenantId, x.ProjectId, x.Status })
            .HasDatabaseName("ix_pa_project_status");
    }
}

internal sealed class PaymentApplicationLineConfiguration : IEntityTypeConfiguration<PaymentApplicationLine>
{
    public void Configure(EntityTypeBuilder<PaymentApplicationLine> builder)
    {
        builder.ToTable("payment_application_lines", ContractsDbContext.Schema);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever().IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(x => x.BoqItemId).HasColumnName("boq_item_id").IsRequired();
        builder.Property(x => x.WorkPackageId).HasColumnName("work_package_id").IsRequired();
        builder.Property(x => x.Rate).HasColumnName("rate").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.UnitCode).HasColumnName("unit_code").HasMaxLength(32).IsRequired();
        builder.Property(x => x.PreviousQty).HasColumnName("previous_qty").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.CurrentQty).HasColumnName("current_qty").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.CumulativeQty).HasColumnName("cumulative_qty").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.PreviousAmount).HasColumnName("previous_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CurrentAmount).HasColumnName("current_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CumulativeAmount).HasColumnName("cumulative_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.BoqQty).HasColumnName("boq_qty").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.OverBoq).HasColumnName("over_boq").IsRequired();
        builder.Property(x => x.ProgressVerified).HasColumnName("progress_verified").IsRequired();

        builder.HasOne<BoqItem>()
            .WithMany()
            .HasForeignKey(x => x.BoqItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.ApplicationId, x.BoqItemId })
            .IsUnique()
            .HasDatabaseName("uq_pa_lines_app_boq");
    }
}

internal sealed class PaymentApplicationDeductionConfiguration : IEntityTypeConfiguration<PaymentApplicationDeduction>
{
    public void Configure(EntityTypeBuilder<PaymentApplicationDeduction> builder)
    {
        builder.ToTable("payment_application_deductions", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_pa_deduction_type",
                "deduction_type IN ('back_charge','penalty','withholding_tax','other')");
            t.HasCheckConstraint("ck_pa_deduction_amount_positive", "amount > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever().IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ApplicationId).HasColumnName("application_id").IsRequired();

        builder.Property(x => x.DeductionType)
            .HasColumnName("deduction_type")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseDeductionType(s))
            .IsRequired();

        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(500).IsRequired();
        builder.Property(x => x.Amount).HasColumnName("amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.ReferenceDocumentId).HasColumnName("reference_document_id").IsRequired(false);
        builder.Property(x => x.TaxCodeId).HasColumnName("tax_code_id").IsRequired(false);

        builder.HasIndex(x => new { x.TenantId, x.ApplicationId })
            .HasDatabaseName("ix_pa_deductions_application");
    }
}

internal sealed class CertificateConfiguration : IEntityTypeConfiguration<Certificate>
{
    public void Configure(EntityTypeBuilder<Certificate> builder)
    {
        builder.ToTable("certificates", ContractsDbContext.Schema);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever().IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.CertificateNumber).HasColumnName("certificate_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.ExternalRef).HasColumnName("external_ref").HasMaxLength(128).IsRequired(false);
        builder.Property(x => x.CertifiedDate).HasColumnName("certified_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.ReceivedDate).HasColumnName("received_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.DueDate).HasColumnName("due_date").HasColumnType("date").IsRequired();

        builder.Property(x => x.CertifiedWorkTotal).HasColumnName("certified_work_total").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedVariationTotal).HasColumnName("certified_variation_total").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedGross).HasColumnName("certified_gross").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedAdvanceRecovery).HasColumnName("certified_advance_recovery").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedRetention).HasColumnName("certified_retention").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedDeductions).HasColumnName("certified_deductions").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedNet).HasColumnName("certified_net").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedVat).HasColumnName("certified_vat").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedPayable).HasColumnName("certified_payable").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.DifferenceGross).HasColumnName("difference_gross").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.DifferencePayable).HasColumnName("difference_payable").HasPrecision(19, 4).IsRequired();

        builder.Property(x => x.CertifiedPdfFileId).HasColumnName("certified_pdf_file_id").IsRequired(false);
        builder.Property(x => x.RecordedBy).HasColumnName("recorded_by").IsRequired();

        builder.HasMany(x => x.Differences)
            .WithOne()
            .HasForeignKey(d => d.CertificateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Differences).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => x.ApplicationId)
            .IsUnique()
            .HasDatabaseName("uq_certificates_application");

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.CertificateNumber })
            .IsUnique()
            .HasDatabaseName("uq_certificates_contract_number");
    }
}

internal sealed class CertificateDifferenceConfiguration : IEntityTypeConfiguration<CertificateDifference>
{
    public void Configure(EntityTypeBuilder<CertificateDifference> builder)
    {
        builder.ToTable("certificate_differences", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_cert_diff_scope",
                "scope IN ('line','variation','advance','retention','deduction','vat','other')");
            t.HasCheckConstraint(
                "ck_cert_diff_reason",
                "reason_code IN ('quantity_not_accepted','rate_dispute','work_not_inspected','missing_documents','variation_not_accepted','arithmetic_correction','deduction_added','other')");
            t.HasCheckConstraint(
                "ck_cert_diff_dispute_status",
                "dispute_status IN ('accepted','disputed','resolved','written_off')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever().IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CertificateId).HasColumnName("certificate_id").IsRequired();

        builder.Property(x => x.Scope)
            .HasColumnName("scope")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseDifferenceScope(s))
            .IsRequired();

        builder.Property(x => x.ApplicationLineId).HasColumnName("application_line_id").IsRequired(false);
        builder.Property(x => x.SubmittedAmount).HasColumnName("submitted_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.CertifiedAmount).HasColumnName("certified_amount").HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.DifferenceAmount).HasColumnName("difference_amount").HasPrecision(19, 4).IsRequired();

        builder.Property(x => x.ReasonCode)
            .HasColumnName("reason_code")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseDifferenceReason(s))
            .IsRequired();

        builder.Property(x => x.Explanation).HasColumnName("explanation").HasMaxLength(1000).IsRequired(false);

        builder.Property(x => x.DisputeStatus)
            .HasColumnName("dispute_status")
            .HasMaxLength(32)
            .HasConversion(
                v => v.ToDbString(),
                s => ContractEnumExtensions.ParseDisputeStatus(s))
            .IsRequired();

        builder.Property(x => x.ResolvedInApplicationId).HasColumnName("resolved_in_application_id").IsRequired(false);

        builder.HasIndex(x => new { x.TenantId, x.CertificateId })
            .HasDatabaseName("ix_cert_diff_certificate");
    }
}
