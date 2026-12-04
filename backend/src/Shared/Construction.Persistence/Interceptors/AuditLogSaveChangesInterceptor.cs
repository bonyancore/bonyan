using System.Data.Common;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using Construction.Kernel.Audit;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Persistence.Interceptors;

/// <summary>
/// Captures opt-in <see cref="IAuditLoggedEntity"/> mutations and writes append-only hash-chained
/// audit rows via <see cref="IAuditTrailWriter"/> on the caller's explicit transaction (PLT-109).
/// Must be registered strictly AFTER <see cref="AuditSaveChangesInterceptor"/> so captured snapshots
/// include final stamped <c>CreatedAt</c>/<c>CreatedBy</c>/<c>UpdatedAt</c>/<c>UpdatedBy</c> values.
/// Never opens, commits, rolls back, or disposes caller transactions.
/// </summary>
public sealed class AuditLogSaveChangesInterceptor(
    IAuditTrailWriter auditTrailWriter,
    ITenantContext tenantContext,
    IUserContext userContext) : SaveChangesInterceptor
{
    private const string MaskValue = "***";

    private static readonly JsonWriterOptions SnapshotWriterOptions = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IAuditTrailWriter _auditTrailWriter =
        auditTrailWriter ?? throw new ArgumentNullException(nameof(auditTrailWriter));
    private readonly ITenantContext _tenantContext =
        tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
    private readonly IUserContext _userContext =
        userContext ?? throw new ArgumentNullException(nameof(userContext));

    private readonly ConditionalWeakTable<DbContext, PendingBatchState> _pendingByContext = new();

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            ContextTransactionState.For(eventData.Context)
                .EnsureUsableForDatabaseOperation(eventData.Context, "SaveChanges");

            if (HasPendingAuditedEntities(eventData.Context))
            {
                throw new NotSupportedException(
                    "Synchronous SaveChanges is not supported when saving IAuditLoggedEntity changes. Use SaveChangesAsync inside an explicit transaction.");
            }
        }

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is null)
        {
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        var context = eventData.Context;
        var state = ContextTransactionState.For(context);
        state.EnsureUsableForDatabaseOperation(context, "SaveChangesAsync");

        var entries = CaptureAuditedEntries(context);
        if (entries.Count == 0)
        {
            _pendingByContext.Remove(context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        state.EnterAuditSave();
        try
        {
            if (!_tenantContext.HasTenant || !_tenantContext.Current.IsValid)
            {
                throw new InvalidOperationException(
                    "Cannot persist IAuditLoggedEntity changes without a valid active tenant context.");
            }

            if (!context.Database.IsRelational())
            {
                _pendingByContext.AddOrUpdate(
                    context,
                    new PendingBatchState(
                        _tenantContext.Current.Value,
                        ResolveActorUserId(),
                        Connection: null,
                        Transaction: null,
                        entries));
                return base.SavingChangesAsync(eventData, result, cancellationToken);
            }

            var currentTx = context.Database.CurrentTransaction
                ?? throw new InvalidOperationException(
                    "Audited SaveChangesAsync requires an explicit caller-owned transaction (Database.CurrentTransaction is null).");

            var dbConnection = context.Database.GetDbConnection();
            var dbTransaction = currentTx.GetDbTransaction();

            _pendingByContext.AddOrUpdate(
                context,
                new PendingBatchState(
                    _tenantContext.Current.Value,
                    ResolveActorUserId(),
                    dbConnection,
                    dbTransaction,
                    entries));

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
        catch
        {
            _pendingByContext.Remove(context);
            state.ExitAuditSave();
            throw;
        }
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is null
            || !_pendingByContext.TryGetValue(eventData.Context, out var pending))
        {
            return await base.SavedChangesAsync(eventData, result, cancellationToken).ConfigureAwait(false);
        }

        _pendingByContext.Remove(eventData.Context);

        var context = eventData.Context;
        var state = ContextTransactionState.For(context);

        try
        {
            // Defense-in-depth backstop for non-ModuleDbContext callers passing acceptAllChangesOnSuccess: false.
            foreach (var capture in pending.Entries)
            {
                if (capture.OriginalState != EntityState.Deleted
                    && capture.Entry is not null
                    && capture.Entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                {
                    state.MarkAuditWriteFailed("SaveChangesAsync(acceptAllChangesOnSuccess: false) is not supported for IAuditLoggedEntity.");
                    throw new NotSupportedException(
                        "SaveChangesAsync(acceptAllChangesOnSuccess: false) is not supported for IAuditLoggedEntity.");
                }
            }

            if (context.Database.IsRelational())
            {
                var currentTx = context.Database.CurrentTransaction;
                if (currentTx is null
                    || !ReferenceEquals(currentTx.GetDbTransaction(), pending.Transaction)
                    || !ReferenceEquals(context.Database.GetDbConnection(), pending.Connection))
                {
                    state.MarkAuditWriteFailed("Physical DbConnection or DbTransaction changed between SavingChangesAsync and SavedChangesAsync.");
                    throw new InvalidOperationException(
                        "Physical DbConnection or DbTransaction changed during audited SaveChangesAsync.");
                }

                foreach (var capture in pending.Entries)
                {
                    var record = BuildAuditRecord(pending, capture);
                    await _auditTrailWriter.WriteAsync(
                        pending.Connection!,
                        pending.Transaction!,
                        record,
                        cancellationToken).ConfigureAwait(false);
                }
            }

            return await base.SavedChangesAsync(eventData, result, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Separate Usability from Outcome: mark Terminal immediately to block Commit/SQL,
            // leaving Outcome unconfirmed until the sole transaction owner completes RollbackAsync.
            state.MarkAuditWriteFailed("Audit persistence failed in SavedChangesAsync.");
            throw;
        }
        finally
        {
            state.ExitAuditSave();
        }
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        CleanupOnNonSuccess(eventData.Context, "SaveChangesFailedAsync");
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        CleanupOnNonSuccess(eventData.Context, "SaveChangesFailed");
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesCanceledAsync(
        DbContextEventData eventData,
        CancellationToken cancellationToken = default)
    {
        CleanupOnNonSuccess(eventData.Context, "SaveChangesCanceledAsync");
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        CleanupOnNonSuccess(eventData.Context, "SaveChangesCanceled");
        base.SaveChangesCanceled(eventData);
    }

    private void CleanupOnNonSuccess(DbContext? context, string reason)
    {
        if (context is not null)
        {
            var hadPending = _pendingByContext.Remove(context);
            var state = ContextTransactionState.For(context);
            if (hadPending)
            {
                state.MarkAuditWriteFailed($"Audited SaveChanges aborted ({reason}); DbContext is terminal.");
            }

            state.ExitAuditSave();
        }
    }

    private Guid? ResolveActorUserId()
    {
        if (!_userContext.IsAuthenticated)
        {
            return null;
        }

        if (!_userContext.UserId.HasValue)
        {
            throw new InvalidOperationException(
                "IUserContext contract violation: IsAuthenticated is true but UserId is null.");
        }

        return _userContext.UserId.Value;
    }

    private static bool HasPendingAuditedEntities(DbContext context) =>
        context.ChangeTracker.Entries()
            .Any(e => e.Entity is IAuditLoggedEntity
                && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

    private static List<PendingAuditCapture> CaptureAuditedEntries(DbContext context)
    {
        var list = new List<PendingAuditCapture>();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is not IAuditLoggedEntity audited)
            {
                continue;
            }

            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var maskedProps = GetMaskedPropertyNames(entry.Entity.GetType());
            var originalState = entry.State;

            if (originalState == EntityState.Deleted)
            {
                // Phase 1 eager capture: AcceptAllChanges() transitions Deleted -> Detached before SavedChangesAsync!
                var beforeJson = SerializePropertyValues(entry.OriginalValues, maskedProps);
                var fields = entry.OriginalValues.Properties.Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
                list.Add(new PendingAuditCapture(
                    OriginalState: EntityState.Deleted,
                    Entry: null,
                    AuditedEntity: null,
                    ModuleCode: audited.AuditModuleCode,
                    EntityType: audited.AuditEntityType,
                    EntityId: audited.AuditEntityId,
                    ProjectId: audited.AuditProjectId,
                    BeforeJson: beforeJson,
                    ChangedFields: fields,
                    MaskedProperties: maskedProps));
            }
            else if (originalState == EntityState.Modified)
            {
                var beforeJson = SerializePropertyValues(entry.OriginalValues, maskedProps);
                var modifiedFields = entry.Properties
                    .Where(p => p.IsModified)
                    .Select(p => p.Metadata.Name)
                    .OrderBy(n => n, StringComparer.Ordinal)
                    .ToArray();

                list.Add(new PendingAuditCapture(
                    OriginalState: EntityState.Modified,
                    Entry: entry,
                    AuditedEntity: audited,
                    ModuleCode: audited.AuditModuleCode,
                    EntityType: audited.AuditEntityType,
                    EntityId: audited.AuditEntityId,
                    ProjectId: audited.AuditProjectId,
                    BeforeJson: beforeJson,
                    ChangedFields: modifiedFields,
                    MaskedProperties: maskedProps));
            }
            else // Added
            {
                var allFields = entry.CurrentValues.Properties
                    .Select(p => p.Name)
                    .OrderBy(n => n, StringComparer.Ordinal)
                    .ToArray();

                list.Add(new PendingAuditCapture(
                    OriginalState: EntityState.Added,
                    Entry: entry,
                    AuditedEntity: audited,
                    ModuleCode: audited.AuditModuleCode,
                    EntityType: audited.AuditEntityType,
                    EntityId: audited.AuditEntityId,
                    ProjectId: audited.AuditProjectId,
                    BeforeJson: null,
                    ChangedFields: allFields,
                    MaskedProperties: maskedProps));
            }
        }

        return list;
    }

    private static AuditTrailRecord BuildAuditRecord(PendingBatchState batch, PendingAuditCapture capture)
    {
        var action = capture.OriginalState switch
        {
            EntityState.Added => "create",
            EntityState.Modified => "update",
            EntityState.Deleted => "delete",
            _ => "update"
        };

        string? afterJson = null;
        var entityId = capture.EntityId;
        var projectId = capture.ProjectId;

        if (capture.OriginalState != EntityState.Deleted && capture.Entry is not null)
        {
            // Phase 2 post-save capture: includes DB-generated PKs, xmin RowVersion, defaults, computed columns.
            afterJson = SerializePropertyValues(capture.Entry.CurrentValues, capture.MaskedProperties);
            if (capture.AuditedEntity is not null)
            {
                entityId = capture.AuditedEntity.AuditEntityId;
                projectId = capture.AuditedEntity.AuditProjectId;
            }
        }

        return new AuditTrailRecord(
            TenantId: batch.TenantId,
            UserId: batch.ActorUserId,
            ModuleCode: capture.ModuleCode,
            EntityType: capture.EntityType,
            EntityId: entityId,
            Action: action,
            Before: capture.BeforeJson,
            After: afterJson,
            Reason: null,
            IpAddress: null,
            CorrelationId: null,
            ProjectId: projectId,
            ActorType: batch.ActorUserId.HasValue ? "user" : "system",
            ChangedFields: capture.ChangedFields,
            UserAgent: null);
    }

    private static HashSet<string> GetMaskedPropertyNames(Type entityType)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prop in entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetCustomAttribute<AuditMaskedAttribute>() is not null)
            {
                result.Add(prop.Name);
            }
        }

        return result;
    }

    private static string SerializePropertyValues(PropertyValues values, HashSet<string> maskedProperties)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, SnapshotWriterOptions))
        {
            writer.WriteStartObject();
            foreach (var prop in values.Properties.OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                writer.WritePropertyName(prop.Name);
                if (maskedProperties.Contains(prop.Name))
                {
                    writer.WriteStringValue(MaskValue);
                    continue;
                }

                var raw = values[prop];
                WriteValue(writer, raw);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case string s:
                writer.WriteStringValue(s);
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            case int i:
                writer.WriteNumberValue(i);
                break;
            case long l:
                writer.WriteNumberValue(l);
                break;
            case uint ui:
                writer.WriteNumberValue(ui);
                break;
            case ulong ul:
                writer.WriteNumberValue(ul);
                break;
            case short sh:
                writer.WriteNumberValue(sh);
                break;
            case byte by:
                writer.WriteNumberValue(by);
                break;
            case decimal dec:
                writer.WriteNumberValue(dec);
                break;
            case double dbl:
                writer.WriteNumberValue(dbl);
                break;
            case float flt:
                writer.WriteNumberValue(flt);
                break;
            case Guid g:
                writer.WriteStringValue(g.ToString("D"));
                break;
            case DateTime dt:
                writer.WriteStringValue(dt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", System.Globalization.CultureInfo.InvariantCulture));
                break;
            case DateTimeOffset dto:
                writer.WriteStringValue(dto.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", System.Globalization.CultureInfo.InvariantCulture));
                break;
            case TenantId tid:
                writer.WriteStringValue(tid.Value.ToString("D"));
                break;
            case Enum e:
                writer.WriteStringValue(e.ToString());
                break;
            default:
                writer.WriteStringValue(value.ToString());
                break;
        }
    }

    private sealed record PendingBatchState(
        Guid TenantId,
        Guid? ActorUserId,
        DbConnection? Connection,
        DbTransaction? Transaction,
        List<PendingAuditCapture> Entries);

    private sealed record PendingAuditCapture(
        EntityState OriginalState,
        EntityEntry? Entry,
        IAuditLoggedEntity? AuditedEntity,
        string ModuleCode,
        string EntityType,
        Guid? EntityId,
        Guid? ProjectId,
        string? BeforeJson,
        string[] ChangedFields,
        HashSet<string> MaskedProperties);
}

