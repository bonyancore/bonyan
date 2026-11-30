using Construction.Procurement.Core.Domain.PurchaseRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class PurchaseRequestConfiguration : IEntityTypeConfiguration<PurchaseRequest>
{
    public void Configure(EntityTypeBuilder<PurchaseRequest> builder)
    {
        builder.ToTable("purchase_requests", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint(
                "ck_purchase_requests_status",
                "status IN ('draft', 'submitted', 'rejected', 'approved', 'partly_ordered', 'ordered', 'partly_delivered', 'delivered', 'closed', 'cancelled')");
            table.HasCheckConstraint(
                "ck_purchase_requests_budget_result",
                "budget_result IS NULL OR budget_result IN ('within_budget', 'soft_overrun', 'hard_block')");
        });

        builder.HasKey(request => request.Id);
        builder.HasAlternateKey(request => new { request.TenantId, request.Id });

        builder.Property(request => request.Id).ValueGeneratedNever();
        builder.Property(request => request.TenantId).IsRequired();
        builder.Property(request => request.ProjectId).IsRequired();
        builder.Property(request => request.Status)
            .HasConversion(new EnumToSnakeCaseConverter<PurchaseRequestStatus>())
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(request => request.BudgetResult)
            .HasConversion(new EnumToSnakeCaseConverter<BudgetReviewResult>())
            .HasMaxLength(32);
        builder.Property(request => request.ApprovalReason);
        builder.Property(request => request.RejectionReason);
        builder.Property(request => request.CancellationReason);

        builder.Property(request => request.CreatedAt).IsRequired();
        builder.Property(request => request.CreatedBy);
        builder.Property(request => request.UpdatedAt).IsRequired();
        builder.Property(request => request.UpdatedBy);

        builder.HasIndex(request => new { request.TenantId, request.ProjectId, request.Status })
            .HasDatabaseName("ix_purchase_requests_tenant_project_status");
        builder.HasIndex(request => new { request.TenantId, request.CreatedAt, request.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_purchase_requests_tenant_created_id");

        builder.HasMany(request => request.Items)
            .WithOne()
            .HasForeignKey(item => new { item.TenantId, item.PurchaseRequestId })
            .HasPrincipalKey(request => new { request.TenantId, request.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(request => request.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
