using Construction.Cost.Core.Domain.Budgets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

internal sealed class BudgetTransferConfiguration : IEntityTypeConfiguration<CostBudgetTransfer>
{
    public void Configure(EntityTypeBuilder<CostBudgetTransfer> b)
    {
        b.ToTable("budget_transfers", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.BudgetId).IsRequired();
        b.Property(x => x.Reason).IsRequired();

        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();

        b.HasIndex(x => new { x.TenantId, x.BudgetId })
            .HasDatabaseName("ix_budget_transfers_tenant_budget");

        b.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(l => l.TransferId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class BudgetTransferLineConfiguration : IEntityTypeConfiguration<CostBudgetTransferLine>
{
    public void Configure(EntityTypeBuilder<CostBudgetTransferLine> b)
    {
        b.ToTable("budget_transfer_lines", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TransferId).IsRequired();
        b.Property(x => x.BudgetLineId).IsRequired();
        b.Property(x => x.DeltaAmount).HasColumnType("numeric(18,4)").IsRequired();

        b.HasIndex(x => new { x.TransferId })
            .HasDatabaseName("ix_budget_transfer_lines_transfer");
    }
}
