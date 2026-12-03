using Construction.Cost.Core.Domain.Budgets;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Persistence;

public sealed class CostDbContext(DbContextOptions<CostDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "cost";

    public DbSet<CostBudget> Budgets => Set<CostBudget>();
    public DbSet<CostBudgetLine> BudgetLines => Set<CostBudgetLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CostDbContext).Assembly);
    }
}
