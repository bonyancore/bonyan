using Construction.Platform.Contracts;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Core.Application.Imports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Imports;

/// <summary>
/// What every Core import type shares (COR-110). Platform owns upload, dry run and commit; a handler
/// applies the same rules as a manual create and writes only core tables.
/// </summary>
internal abstract class CoreImportHandler(CoreDbContext db, ITenantContext tenant, IClock clock) : IImportTypeHandler
{
    public abstract string Code { get; }

    public string OwnerModule => "core";

    public abstract string PermissionCode { get; }

    public abstract string NameAr { get; }

    public abstract string NameEn { get; }

    public abstract IReadOnlyList<ImportColumn> Columns { get; }

    public bool SupportsSkipErrors => true;

    public int MaxRows => 5_000;

    public bool RequiresSecondVerification => false;

    protected ITenantContext Tenant => tenant;

    protected IClock Clock => clock;

    public async Task<ImportValidationResult> ValidateAsync(
        IReadOnlyList<ImportRowInput> rows,
        ImportContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // Row-level security needs a transaction on the context.
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var issues = new List<ImportValidationIssue>();
        await ValidateRowsAsync(db, rows, issues, cancellationToken).ConfigureAwait(false);
        return new ImportValidationResult(issues);
    }

    public async Task<IReadOnlyList<Guid>> CommitChunkAsync(
        IReadOnlyList<ImportRowInput> rows,
        ImportContext context,
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(context);

        await using var coreDb = new CoreDbContext(
            new DbContextOptionsBuilder<CoreDbContext>()
                .UseNpgsql(connection)
                .UseSnakeCaseNamingConvention()
                .Options,
            tenant);
        await coreDb.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);

        var ids = await WriteRowsAsync(
            coreDb, new EfOutboxWriter(coreDb, tenant, clock), rows, context, connection, transaction,
            cancellationToken).ConfigureAwait(false);

        // This context has no audit interceptor, so the audit columns are stamped here.
        var now = clock.UtcNow.UtcDateTime;
        foreach (var entry in coreDb.ChangeTracker.Entries<IAuditableEntity>().Where(e => e.State == EntityState.Added))
        {
            entry.Entity.CreatedAt = now;
            entry.Entity.CreatedBy = context.ActorId;
            entry.Entity.UpdatedAt = now;
            entry.Entity.UpdatedBy = context.ActorId;
        }

        await coreDb.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await AfterSaveAsync(coreDb, cancellationToken).ConfigureAwait(false);
        return ids;
    }

    /// <summary>Checks the whole file at once; no query per row.</summary>
    protected abstract Task ValidateRowsAsync(
        CoreDbContext context,
        IReadOnlyList<ImportRowInput> rows,
        List<ImportValidationIssue> issues,
        CancellationToken ct);

    /// <summary>Adds one chunk to the context and returns one id per row, in row order.</summary>
    protected abstract Task<IReadOnlyList<Guid>> WriteRowsAsync(
        CoreDbContext context,
        EfOutboxWriter outbox,
        IReadOnlyList<ImportRowInput> rows,
        ImportContext import,
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken ct);

    protected virtual Task AfterSaveAsync(CoreDbContext context, CancellationToken ct) => Task.CompletedTask;

    protected static string? Text(ImportRowInput row, string key) =>
        row.Raw.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    // At dry run the parsed value is a number or a bool; at commit it has been read back from jsonb.
    protected static decimal? Number(ImportRowInput row, string key)
    {
        if (!row.Parsed.TryGetValue(key, out var value) || value is null) return null;
        if (value is JsonElement element)
            return element.ValueKind == JsonValueKind.Number ? element.GetDecimal() : null;
        return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }

    protected static bool Flag(ImportRowInput row, string key) =>
        row.Parsed.TryGetValue(key, out var value)
        && value switch
        {
            bool flag => flag,
            JsonElement element => element.ValueKind == JsonValueKind.True,
            _ => false
        };

    /// <summary>
    /// True when a typed cell was filled but could not be read. Platform reports that error itself; the
    /// handler only needs to know the row will not be written, so later rows must not depend on it.
    /// </summary>
    protected bool HasUnreadableCell(ImportRowInput row) => Columns.Any(column =>
        column.Type is ImportColumnType.Number or ImportColumnType.WholeNumber or ImportColumnType.Boolean
        && Text(row, column.Key) is not null
        && !row.Parsed.ContainsKey(column.Key));
}
