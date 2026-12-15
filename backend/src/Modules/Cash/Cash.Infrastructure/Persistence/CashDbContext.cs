using Construction.Cash.Core.Domain;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence;

public sealed class CashDbContext(DbContextOptions<CashDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "cash";

    public DbSet<Receivable> Receivables => Set<Receivable>();
    public DbSet<Payable> Payables => Set<Payable>();
    public DbSet<ForecastDirtyState> ForecastDirtyStates => Set<ForecastDirtyState>();
    public DbSet<PayablePlanAudit> PayablePlanAudits => Set<PayablePlanAudit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CashDbContext).Assembly);
    }
}
