using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Construction.Cost.Infrastructure.Persistence;

/// <summary>
/// Keeps Cost migration tooling isolated from unrelated application modules and their runtime startup.
/// The placeholder connection is only stored in DbContextOptions; migration generation does not connect.
/// </summary>
public sealed class CostDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CostDbContext>
{
    public CostDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("COST_DESIGN_TIME_CONNECTION")
            ?? "Host=127.0.0.1;Database=cost_design_time;Username=app";

        var options = new DbContextOptionsBuilder<CostDbContext>()
            .UseNpgsql(
                connectionString,
                postgres => postgres.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    CostDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CostDbContext(options, new SettableTenantContext());
    }
}
