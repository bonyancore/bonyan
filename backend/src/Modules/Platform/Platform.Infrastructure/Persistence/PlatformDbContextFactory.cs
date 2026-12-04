using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Construction.Platform.Infrastructure.Persistence;

/// <summary>
/// Isolated design-time factory for EF Core CLI migrations (<c>dotnet ef database update</c>,
/// <c>dotnet ef migrations</c>). Constructs <see cref="PlatformDbContext"/> without runtime
/// application interceptors (<c>SingleContextTransactionGuardInterceptor</c>,
/// <c>AuditLogSaveChangesInterceptor</c>, <c>TenantTransactionInterceptor</c>,
/// <c>ContextStateCommandInterceptor</c>) so EF Core's <c>Migrator</c> can apply multiple
/// migrations sequentially in separate transactions without weakening any runtime Unit-of-Work
/// or fail-closed transaction guard.
/// </summary>
public sealed class PlatformDbContextFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    public PlatformDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Migrations")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            // Non-credential placeholder overridden by `dotnet ef database update --connection ...`.
            ?? "Host=127.0.0.1;Port=5432;Database=construction;Username=postgres";

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new PlatformDbContext(options, new DesignTimeNullTenantContext());
    }

    private sealed class DesignTimeNullTenantContext : ITenantContext
    {
        public bool HasTenant => false;

        public TenantId Current =>
            throw new InvalidOperationException("Ambient tenant context is not available during design-time EF migrations.");
    }
}

