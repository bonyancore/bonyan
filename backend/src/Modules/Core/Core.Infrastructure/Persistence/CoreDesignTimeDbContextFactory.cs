using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Construction.Core.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef migrations add` work without the API Host.
/// Usage: dotnet ef migrations add ^<Name^> --project src\Modules\Core\Core.Infrastructure
/// </summary>
internal sealed class CoreDesignTimeDbContextFactory : IDesignTimeDbContextFactory<CoreDbContext>
{
    public CoreDbContext CreateDbContext(string[] args)
    {
        var config = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .Build();

        var connectionString = config.GetConnectionString("Default")
            ?? "Host=localhost;Port=5432;Database=construction;Username=postgres;Password=postgres_dev";

        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(connectionString, n => n.MigrationsHistoryTable(
                "__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        var tenantContext = new SettableTenantContext();
        return new CoreDbContext(options, tenantContext);
    }
}
