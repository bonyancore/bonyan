using Construction.Procurement.Core.Domain.SupplierInvoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class SupplierInvoiceConfiguration : IEntityTypeConfiguration<SupplierInvoice>
{
    public void Configure(EntityTypeBuilder<SupplierInvoice> builder)
    {
        builder.ToTable("supplier_invoices", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_supplier_invoices_status", "status IN ('draft', 'matched', 'requires_review', 'disputed', 'pending_approval', 'approved', 'posted', 'on_hold', 'rejected', 'cancelled', 'reversed')");
            table.HasCheckConstraint("ck_supplier_invoices_amounts", "subtotal_amount >= 0 AND tax_amount >= 0 AND printed_gross_amount >= 0 AND deduction_amount >= 0 AND withholding_rate_pct BETWEEN 0 AND 100 AND withholding_amount >= 0 AND stamp_amount >= 0 AND total_amount >= 0 AND amount_paid >= 0 AND amount_paid <= total_amount");
            table.HasCheckConstraint("ck_supplier_invoices_document_type", "document_type IN ('invoice', 'credit_note', 'debit_note')");
            table.HasCheckConstraint("ck_supplier_invoices_dates", "due_date >= invoice_date");
        });
        builder.HasKey(item => item.Id);
        builder.HasAlternateKey(item => new { item.TenantId, item.Id }).HasName("ak_supplier_invoices_tenant_id");
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.TenantId).IsRequired();
        builder.Property(item => item.InvoiceNumber).HasMaxLength(64);
        builder.Property(item => item.SupplierInvoiceNumber).HasMaxLength(128).IsRequired();
        builder.Property(item => item.SupplierInvoiceNumberNormalized).HasMaxLength(128).IsRequired();
        builder.Property(item => item.ProjectId).IsRequired();
        builder.Property(item => item.SupplierId).IsRequired();
        builder.Property(item => item.PurchaseOrderId).IsRequired();
        builder.Property(item => item.PurchaseOrderVersionId);
        builder.Property(item => item.DocumentType).HasConversion(new EnumToSnakeCaseConverter<SupplierInvoiceType>()).HasMaxLength(16).IsRequired();
        builder.Property(item => item.OriginalInvoiceId);
        builder.Property(item => item.TaxCode).HasMaxLength(64);
        builder.Property(item => item.InvoiceDate).IsRequired();
        builder.Property(item => item.DueDate).IsRequired();
        builder.Property(item => item.Currency).HasMaxLength(3).IsRequired();
        builder.Property(item => item.SubtotalAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.TaxAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.PrintedGrossAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.DeductionAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.WithholdingRatePct).HasPrecision(7, 4).IsRequired();
        builder.Property(item => item.WithholdingAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.StampAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.TotalAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.AmountPaid).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.Status).HasConversion(new EnumToSnakeCaseConverter<SupplierInvoiceStatus>()).HasMaxLength(24).IsRequired();
        builder.Property(item => item.ApprovalInstanceId);
        builder.Property(item => item.SubmittedBy);
        builder.Property(item => item.SubmittedAt);
        builder.Property(item => item.RegisteredAt);
        builder.Property(item => item.PostedAt);
        builder.Property(item => item.DisputeReason).HasMaxLength(2000);
        builder.Property(item => item.DisputeResolutionNote).HasMaxLength(2000);
        builder.Property(item => item.DisputeResolvedBy);
        builder.Property(item => item.DisputeResolvedAt);
        builder.Property(item => item.DisputeFromStatus).HasMaxLength(32);
        builder.Property(item => item.VarianceAcceptedBy);
        builder.Property(item => item.VarianceAcceptedAt);
        builder.Property(item => item.VarianceAcceptanceNote).HasMaxLength(2000);
        builder.Property(item => item.HoldReason).HasMaxLength(2000);
        builder.Property(item => item.Comment).HasMaxLength(2000);
        builder.Property(item => item.CreatedAt).IsRequired();
        builder.Property(item => item.CreatedBy);
        builder.Property(item => item.UpdatedAt).IsRequired();
        builder.Property(item => item.UpdatedBy);
        builder.Property(item => item.RowVersion).IsRowVersion();
        builder.Ignore(item => item.PendingIntegrationEvents);
        builder.HasIndex(item => new { item.TenantId, item.SupplierId, item.SupplierInvoiceNumberNormalized })
            .IsUnique().HasFilter("status NOT IN ('rejected', 'cancelled')")
            .HasDatabaseName("ux_supplier_invoices_tenant_supplier_number");
        builder.HasIndex(item => new { item.TenantId, item.InvoiceNumber }).IsUnique()
            .HasFilter("invoice_number IS NOT NULL").HasDatabaseName("ux_supplier_invoices_tenant_number");
        builder.HasIndex(item => new { item.TenantId, item.ProjectId, item.Status, item.InvoiceDate })
            .HasDatabaseName("ix_supplier_invoices_tenant_project_status_date");
        builder.HasIndex(item => new { item.TenantId, item.OriginalInvoiceId })
            .HasDatabaseName("ix_supplier_invoices_tenant_original");
        builder.HasOne<Construction.Procurement.Core.Domain.PurchaseOrders.PurchaseOrder>().WithMany()
            .HasForeignKey(item => new { item.TenantId, item.PurchaseOrderId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Construction.Procurement.Core.Domain.PurchaseOrders.PurchaseOrderVersion>().WithMany()
            .HasForeignKey(item => new { item.TenantId, item.PurchaseOrderVersionId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Lines).WithOne().HasForeignKey(line => new { line.TenantId, line.SupplierInvoiceId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}
