using Construction.Cost.Core.Domain.Budgets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

internal sealed class BudgetLineConfiguration : IEntityTypeConfiguration<CostBudgetLine>
{
    public void Configure(EntityTypeBuilder<CostBudgetLine> b)
    {
        b.ToTable("budget_lines", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.BudgetId).IsRequired();
        b.Property(x => x.WorkPackageId).IsRequired();
        b.Property(x => x.CostCodeId).IsRequired();

        foreach (var category in new[] { "Material", "Labour", "Subcontract", "Equipment", "Other" })
        {
            b.Property<decimal>(category).HasColumnType("numeric(18,4)").IsRequired();
        }

        b.Property(x => x.TotalAmount).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.BudgetQty).HasColumnType("numeric(18,4)");
        b.Property(x => x.BudgetUnitRate).HasColumnType("numeric(18,4)");
        b.Property(x => x.UnitCode);

        b.Property(x => x.ReferenceStatus)
            .HasConversion(
                status => status == BudgetReferenceStatus.Verified ? "verified" : "unverified",
                value => value == "verified" ? BudgetReferenceStatus.Verified : BudgetReferenceStatus.Unverified)
            .HasMaxLength(12)
            .IsRequired();

        // One line per (budget, work package, cost code).
        b.HasIndex(x => new { x.TenantId, x.BudgetId, x.WorkPackageId, x.CostCodeId })
            .IsUnique()
            .HasDatabaseName("ux_budget_lines_budget_wp_cost_code");

        b.HasIndex(x => new { x.TenantId, x.BudgetId })
            .HasDatabaseName("ix_budget_lines_tenant_budget");

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_budget_lines_categories_non_negative",
                "material >= 0 AND labour >= 0 AND subcontract >= 0 AND equipment >= 0 AND other >= 0");
            t.HasCheckConstraint("ck_budget_lines_total_is_sum",
                "total_amount = material + labour + subcontract + equipment + other");
            t.HasCheckConstraint("ck_budget_lines_qty_rate_pair",
                "(budget_qty IS NULL) = (budget_unit_rate IS NULL)");
            t.HasCheckConstraint("ck_budget_lines_qty_rate_non_negative",
                "(budget_qty IS NULL OR budget_qty >= 0) AND (budget_unit_rate IS NULL OR budget_unit_rate >= 0)");
            t.HasCheckConstraint("ck_budget_lines_value_within_total",
                "budget_qty IS NULL OR round(budget_qty * budget_unit_rate, 4) <= total_amount");
            t.HasCheckConstraint("ck_budget_lines_reference_status",
                "reference_status IN ('unverified','verified')");
        });
    }
}
