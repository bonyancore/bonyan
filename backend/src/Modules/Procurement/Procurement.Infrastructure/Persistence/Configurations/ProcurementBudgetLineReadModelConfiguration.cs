using Construction.Procurement.Infrastructure.ReadModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class ProcurementBudgetLineReadModelConfiguration : IEntityTypeConfiguration<ProcurementBudgetLineReadModel>
{
    public void Configure(EntityTypeBuilder<ProcurementBudgetLineReadModel> builder)
    {
        builder.ToTable("budget_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_procurement_budget_lines_version", "budget_version > 0");
            table.HasCheckConstraint("ck_procurement_budget_lines_amount", "budget_amount >= 0");
            table.HasCheckConstraint("ck_procurement_budget_lines_quantity", "budget_quantity IS NULL OR budget_quantity >= 0");
        });

        builder.HasKey(line => new { line.TenantId, line.ProjectId, line.WorkPackageId, line.CostCodeId });
        builder.Property(line => line.TenantId).IsRequired();
        builder.Property(line => line.BudgetId).IsRequired();
        builder.Property(line => line.BudgetVersion).IsRequired();
        builder.Property(line => line.ProjectId).IsRequired();
        builder.Property(line => line.WorkPackageId).IsRequired();
        builder.Property(line => line.CostCodeId).IsRequired();
        builder.Property(line => line.BudgetAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.Currency).HasMaxLength(3).IsRequired();
        builder.Property(line => line.BudgetQuantity).HasPrecision(18, 4);
        builder.Property(line => line.UnitCode).HasMaxLength(32);
        builder.Property(line => line.UpdatedAt).IsRequired();
        builder.HasIndex(line => new { line.TenantId, line.BudgetId, line.BudgetVersion })
            .HasDatabaseName("ix_procurement_budget_lines_tenant_budget_version");
    }
}
