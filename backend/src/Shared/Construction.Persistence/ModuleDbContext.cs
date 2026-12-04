using Construction.Kernel.Audit;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Interceptors;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;

namespace Construction.Persistence;

/// <summary>Base for every module DbContext: sets the module's schema, conventions, and global filters.</summary>
public abstract class ModuleDbContext(DbContextOptions options, string schema, ITenantContext tenantContext)
    : DbContext(options)
{
    protected ITenantContext TenantContext { get; } = tenantContext;

    internal ContextTransactionState TransactionState { get; } = new();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TransactionState.EnsureUsableForDatabaseOperation(this, "SaveChanges");
        EnsureNoUnsupportedAuditedSave(isSync: true, acceptAllChangesOnSuccess);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        TransactionState.EnsureUsableForDatabaseOperation(this, "SaveChangesAsync");
        if (!acceptAllChangesOnSuccess)
        {
            EnsureNoUnsupportedAuditedSave(isSync: false, acceptAllChangesOnSuccess: false);
        }

        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnsureNoUnsupportedAuditedSave(bool isSync, bool acceptAllChangesOnSuccess)
    {
        var hasAudited = ChangeTracker.Entries()
            .Any(e => e.Entity is IAuditLoggedEntity
                && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

        if (!hasAudited)
        {
            return;
        }

        if (isSync)
        {
            throw new NotSupportedException(
                "Synchronous SaveChanges is not supported when saving IAuditLoggedEntity changes. Use SaveChangesAsync inside an explicit transaction.");
        }

        if (!acceptAllChangesOnSuccess)
        {
            throw new NotSupportedException(
                "SaveChangesAsync(acceptAllChangesOnSuccess: false) is not supported when saving IAuditLoggedEntity changes. Use SaveChangesAsync(acceptAllChangesOnSuccess: true) inside an explicit transaction.");
        }
    }

    /// <summary>
    /// Evaluated dynamically per query execution by EF Core's query compiler.
    /// Returns the active tenant struct when present and valid; otherwise null when unauthenticated.
    /// Throws InvalidOperationException if an active tenant is present but invalid (e.g. default/empty).
    /// </summary>
    public TenantId? CurrentTenantFilterId
    {
        get
        {
            if (!TenantContext.HasTenant)
            {
                return null;
            }

            var current = TenantContext.Current;
            current.EnsureValid();
            return current;
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<TenantId>()
            .HaveConversion<TenantIdValueConverter>();

        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(schema);

        // xmin optimistic concurrency token convention
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(IConcurrencyVersioned).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .Property<uint>(nameof(IConcurrencyVersioned.RowVersion))
                    .IsRowVersion();
            }
        }

        // Apply composed tenant & soft-delete query filters
        modelBuilder.ApplyGlobalQueryFilters(this);

        base.OnModelCreating(modelBuilder);
    }
}
