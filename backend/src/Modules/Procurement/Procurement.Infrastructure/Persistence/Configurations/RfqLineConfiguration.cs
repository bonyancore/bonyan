using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class RfqLineConfiguration : IEntityTypeConfiguration<RfqLine>
{
    public void Configure(EntityTypeBuilder<RfqLine> builder)
    {
        builder.ToTable("rfq_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_rfq_lines_quantity", "quantity > 0");
        });
        builder.HasKey(line => new { line.TenantId, line.RfqId, line.Id });
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.TenantId).IsRequired();
        builder.Property(line => line.RfqId).IsRequired();
        builder.Property(line => line.PurchaseRequestLineId).IsRequired();
        builder.Property(line => line.WorkPackageId).IsRequired();
        builder.Property(line => line.CostCodeId).IsRequired();
        builder.Property(line => line.MaterialId);
        builder.Property(line => line.Description).HasMaxLength(500).IsRequired();
        builder.Property(line => line.Quantity).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.UnitCode).HasMaxLength(32).IsRequired();
        builder.HasIndex(line => new { line.TenantId, line.RfqId, line.PurchaseRequestLineId })
            .IsUnique().HasDatabaseName("ux_rfq_lines_request_line");
        builder.HasIndex(line => new { line.TenantId, line.WorkPackageId, line.CostCodeId })
            .HasDatabaseName("ix_rfq_lines_tenant_work_package_cost_code");
    }
}
