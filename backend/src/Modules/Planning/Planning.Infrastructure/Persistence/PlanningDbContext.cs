using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Planning.Core.Domain.Schedules;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Persistence;

public sealed class PlanningDbContext(DbContextOptions<PlanningDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "planning";

    public DbSet<Schedule> Schedules => Set<Schedule>();
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<ActivityDependency> ActivityDependencies => Set<ActivityDependency>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlanningDbContext).Assembly);
    }
}
