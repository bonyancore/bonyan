using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Construction.Cash.Infrastructure.Persistence;

/// <summary>
/// Keeps Cash migration tooling isolated from the API host. The placeholder connection is only
/// stored in the options; migration generation does not connect to PostgreSQL.
/// </summary>
public sealed class CashDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CashDbContext>
{
    public CashDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("CASH_DESIGN_TIME_CONNECTION")
            ?? "Host=127.0.0.1;Database=cash_design_time;Username=app";

        var options = new DbContextOptionsBuilder<CashDbContext>()
            .UseNpgsql(
                connectionString,
                postgres => postgres.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CashDbContext(options, new SettableTenantContext());
    }
}
