using Construction.Procurement.Core.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class PaymentBatchConfiguration : IEntityTypeConfiguration<PaymentBatch>
{
    public void Configure(EntityTypeBuilder<PaymentBatch> builder)
    {
        builder.ToTable("payment_batches", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_payment_batches_status",
                "status IN ('draft', 'pending_approval', 'approved', 'released', 'partly_executed', 'executed', 'cancelled')");
            table.HasCheckConstraint("ck_payment_batches_total", "total_amount >= 0");
        });
        builder.HasKey(batch => new { batch.TenantId, batch.Id });
        builder.HasAlternateKey(batch => new { batch.TenantId, batch.BatchNumber })
            .HasName("ak_payment_batches_tenant_number");
        builder.Property(batch => batch.Id).ValueGeneratedNever();
        builder.Property(batch => batch.TenantId).IsRequired();
        builder.Property(batch => batch.BatchNumber).HasMaxLength(64).IsRequired();
        builder.Property(batch => batch.ProjectId).IsRequired();
        builder.Property(batch => batch.Currency).HasMaxLength(3).IsRequired();
        builder.Property(batch => batch.TotalAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(batch => batch.Status)
            .HasConversion(new EnumToSnakeCaseConverter<PaymentBatchStatus>())
            .HasMaxLength(24).IsRequired();
        builder.Property(batch => batch.ApprovalInstanceId);
        builder.Property(batch => batch.SubmittedBy);
        builder.Property(batch => batch.SubmittedAt);
        builder.Property(batch => batch.ApprovedBy);
        builder.Property(batch => batch.ApprovedAt);
        builder.Property(batch => batch.ReleasedAt);
        builder.Property(batch => batch.ReleasedBy);
        builder.Property(batch => batch.CancelReason).HasMaxLength(2000);
        builder.Property(batch => batch.CreatedAt).IsRequired();
        builder.Property(batch => batch.CreatedBy);
        builder.Property(batch => batch.UpdatedAt).IsRequired();
        builder.Property(batch => batch.UpdatedBy);
        builder.Property(batch => batch.RowVersion).IsRowVersion();
        builder.Ignore(batch => batch.PendingIntegrationEvents);
        builder.HasIndex(batch => new { batch.TenantId, batch.ProjectId, batch.Status, batch.CreatedAt })
            .HasDatabaseName("ix_payment_batches_tenant_project_status");
        builder.HasMany(batch => batch.Payments)
            .WithOne()
            .HasForeignKey(payment => new { payment.TenantId, payment.PaymentBatchId })
            .HasPrincipalKey(batch => new { batch.TenantId, batch.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_payments_status",
                "status IN ('scheduled', 'released', 'executed', 'failed', 'cancelled', 'reversed')");
            table.HasCheckConstraint("ck_payments_method",
                "method IN ('bank_transfer', 'cheque', 'cash', 'other')");
            table.HasCheckConstraint("ck_payments_amount", "amount > 0");
        });
        builder.HasKey(payment => new { payment.TenantId, payment.Id });
        // A scheduled payment has no number yet, so the uniqueness lives in a filtered index.
        builder.HasIndex(payment => new { payment.TenantId, payment.PaymentNumber })
            .HasDatabaseName("ux_payments_tenant_number")
            .IsUnique()
            .HasFilter("payment_number IS NOT NULL");
        builder.Property(payment => payment.Id).ValueGeneratedNever();
        builder.Property(payment => payment.TenantId).IsRequired();
        builder.Property(payment => payment.PaymentBatchId).IsRequired();
        builder.Property(payment => payment.PaymentNumber).HasMaxLength(64);
        builder.Property(payment => payment.BankAccountId);
        builder.Property(payment => payment.BankNameSnapshot).HasMaxLength(200);
        builder.Property(payment => payment.AccountNameSnapshot).HasMaxLength(200);
        builder.Property(payment => payment.MaskedIbanSnapshot).HasMaxLength(64);
        builder.Property(payment => payment.SupplierId).IsRequired();
        builder.Property(payment => payment.ProjectId).IsRequired();
        builder.Property(payment => payment.ScheduledDate).IsRequired();
        builder.Property(payment => payment.Amount).HasPrecision(18, 4).IsRequired();
        builder.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
        builder.Property(payment => payment.Method)
            .HasConversion(new EnumToSnakeCaseConverter<PaymentMethod>())
            .HasMaxLength(24).IsRequired();
        builder.Property(payment => payment.Status)
            .HasConversion(new EnumToSnakeCaseConverter<PaymentStatus>())
            .HasMaxLength(24).IsRequired();
        builder.Property(payment => payment.BankReference).HasMaxLength(128);
        builder.Property(payment => payment.ExecutedDate);
        builder.Property(payment => payment.ExecutedAt);
        builder.Property(payment => payment.ExecutedBy);
        builder.Property(payment => payment.FailureReason).HasMaxLength(2000);
        builder.Property(payment => payment.ReversalReason).HasMaxLength(2000);
        builder.Property(payment => payment.CreatedAt).IsRequired();
        builder.Property(payment => payment.CreatedBy);
        builder.Property(payment => payment.UpdatedAt).IsRequired();
        builder.Property(payment => payment.UpdatedBy);
        builder.HasIndex(payment => new { payment.TenantId, payment.SupplierId, payment.ScheduledDate })
            .HasDatabaseName("ix_payments_tenant_supplier_date");
        builder.HasMany(payment => payment.Allocations)
            .WithOne()
            .HasForeignKey(allocation => new { allocation.TenantId, allocation.PaymentId })
            .HasPrincipalKey(payment => new { payment.TenantId, payment.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable("payment_allocations", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_payment_allocations_amount", "cash_amount > 0");
            table.HasCheckConstraint("ck_payment_allocations_fraction", "settled_fraction >= 0 AND settled_fraction <= 1");
        });
        builder.HasKey(allocation => new { allocation.TenantId, allocation.Id });
        builder.Property(allocation => allocation.Id).ValueGeneratedNever();
        builder.Property(allocation => allocation.TenantId).IsRequired();
        builder.Property(allocation => allocation.PaymentId).IsRequired();
        builder.Property(allocation => allocation.InvoiceId).IsRequired();
        builder.Property(allocation => allocation.CashAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(allocation => allocation.PaidExVatAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(allocation => allocation.SettledFraction).HasPrecision(18, 12).IsRequired();
        builder.Property(allocation => allocation.WorkPackageId);
        builder.HasIndex(allocation => new { allocation.TenantId, allocation.InvoiceId })
            .HasDatabaseName("ix_payment_allocations_tenant_invoice");
    }
}
