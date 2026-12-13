using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Construction.Persistence.Interceptors;

/// <summary>
/// Enforces the PLT-109 <c>One DbContext per DbTransaction</c> invariant using <see cref="DbContextId"/>
/// (both <c>InstanceId</c> and pooling <c>Lease</c>) and tracks monotonic transaction lifecycle state.
/// Must be registered strictly BEFORE <see cref="TenantTransactionInterceptor"/>.
/// </summary>
public sealed class SingleContextTransactionGuardInterceptor : DbTransactionInterceptor
{
    private sealed record TransactionOwnerRecord(DbContextId OwnerContextId);

    private static readonly ConditionalWeakTable<DbTransaction, TransactionOwnerRecord> TransactionOwners = new();

    /// <summary>
    /// True in production where Architecture.Tests proves this is the sole <see cref="IDbTransactionInterceptor"/>
    /// overriding commit/rollback/failure callbacks.
    /// </summary>
    private readonly bool _soleLifecycleInvariantHolds;

    public SingleContextTransactionGuardInterceptor(bool soleLifecycleInvariantHolds = true)
    {
        _soleLifecycleInvariantHolds = soleLifecycleInvariantHolds;
    }

    public override InterceptionResult<DbTransaction> TransactionStarting(
        DbConnection connection,
        TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result)
    {
        ValidateCanStartNewTransaction(eventData.Context);
        return base.TransactionStarting(connection, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection,
        TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result,
        CancellationToken cancellationToken = default)
    {
        ValidateCanStartNewTransaction(eventData.Context);
        return base.TransactionStartingAsync(connection, eventData, result, cancellationToken);
    }

    /// <summary>
    /// Non-throwing by construction: binds <see cref="DbContextId"/> and sets <c>Phase = Active</c>
    /// strictly before <see cref="TenantTransactionInterceptor.TransactionStarted"/> runs.
    /// </summary>
    public override DbTransaction TransactionStarted(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result)
    {
        BindStartedTransactionNonThrowing(eventData.Context, result);
        return base.TransactionStarted(connection, eventData, result);
    }

    public override ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        BindStartedTransactionNonThrowing(eventData.Context, result);
        return base.TransactionStartedAsync(connection, eventData, result, cancellationToken);
    }

    public override DbTransaction TransactionUsed(
        DbConnection connection,
        TransactionEventData eventData,
        DbTransaction result)
    {
        ValidateAndBindUsedTransaction(eventData.Context, result);
        return base.TransactionUsed(connection, eventData, result);
    }

    public override ValueTask<DbTransaction> TransactionUsedAsync(
        DbConnection connection,
        TransactionEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        ValidateAndBindUsedTransaction(eventData.Context, result);
        return base.TransactionUsedAsync(connection, eventData, result, cancellationToken);
    }

    public override InterceptionResult TransactionCommitting(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result)
    {
        ValidateCommitting(eventData.Context);
        return base.TransactionCommitting(transaction, eventData, result);
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        ValidateCommitting(eventData.Context);
        return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
    }

    public override void TransactionCommitted(
        DbTransaction transaction,
        TransactionEndEventData eventData)
    {
        if (eventData.Context is not null)
        {
            ContextTransactionState.For(eventData.Context).MarkCommitSucceeded();
        }

        base.TransactionCommitted(transaction, eventData);
    }

    public override Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            ContextTransactionState.For(eventData.Context).MarkCommitSucceeded();
        }

        return base.TransactionCommittedAsync(transaction, eventData, cancellationToken);
    }

    public override InterceptionResult TransactionRollingBack(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result)
    {
        HandleRollingBack(eventData.Context);
        return base.TransactionRollingBack(transaction, eventData, result);
    }

    public override ValueTask<InterceptionResult> TransactionRollingBackAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        HandleRollingBack(eventData.Context);
        return base.TransactionRollingBackAsync(transaction, eventData, result, cancellationToken);
    }

    public override void TransactionRolledBack(
        DbTransaction transaction,
        TransactionEndEventData eventData)
    {
        if (eventData.Context is not null)
        {
            ContextTransactionState.For(eventData.Context).MarkRollbackSucceeded();
        }

        base.TransactionRolledBack(transaction, eventData);
    }

    public override Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            ContextTransactionState.For(eventData.Context).MarkRollbackSucceeded();
        }

        return base.TransactionRolledBackAsync(transaction, eventData, cancellationToken);
    }

    /// <summary>Non-throwing by construction: updates monotonic state without masking the primary exception.</summary>
    public override void TransactionFailed(
        DbTransaction transaction,
        TransactionErrorEventData eventData)
    {
        if (eventData.Context is not null)
        {
            ContextTransactionState.For(eventData.Context)
                .RecordTransactionFailure(eventData.Action, eventData.Exception, _soleLifecycleInvariantHolds);
        }

        base.TransactionFailed(transaction, eventData);
    }

    public override Task TransactionFailedAsync(
        DbTransaction transaction,
        TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            ContextTransactionState.For(eventData.Context)
                .RecordTransactionFailure(eventData.Action, eventData.Exception, _soleLifecycleInvariantHolds);
        }

        return base.TransactionFailedAsync(transaction, eventData, cancellationToken);
    }

    public override InterceptionResult CreatingSavepoint(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result)
    {
        EnsureNotTerminalForSavepoint(eventData.Context, "CreateSavepoint");
        return base.CreatingSavepoint(transaction, eventData, result);
    }

    public override ValueTask<InterceptionResult> CreatingSavepointAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        EnsureNotTerminalForSavepoint(eventData.Context, "CreateSavepointAsync");
        return base.CreatingSavepointAsync(transaction, eventData, result, cancellationToken);
    }

    public override InterceptionResult RollingBackToSavepoint(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result)
    {
        EnsureNotTerminalForSavepoint(eventData.Context, "RollbackToSavepoint");
        return base.RollingBackToSavepoint(transaction, eventData, result);
    }

    public override ValueTask<InterceptionResult> RollingBackToSavepointAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        EnsureNotTerminalForSavepoint(eventData.Context, "RollbackToSavepointAsync");
        return base.RollingBackToSavepointAsync(transaction, eventData, result, cancellationToken);
    }

    public override InterceptionResult ReleasingSavepoint(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result)
    {
        EnsureNotTerminalForSavepoint(eventData.Context, "ReleaseSavepoint");
        return base.ReleasingSavepoint(transaction, eventData, result);
    }

    public override ValueTask<InterceptionResult> ReleasingSavepointAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        EnsureNotTerminalForSavepoint(eventData.Context, "ReleaseSavepointAsync");
        return base.ReleasingSavepointAsync(transaction, eventData, result, cancellationToken);
    }

    /// <summary>
    /// For whoever begins a transaction outside EF and later attaches a DbContext to it: call this right
    /// after beginning, so the owner recorded for a reused transaction object is forgotten.
    /// </summary>
    public static void ForgetPreviousOwner(DbTransaction dbTransaction) => TransactionOwners.Remove(dbTransaction);

    private static void ValidateCanStartNewTransaction(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var state = ContextTransactionState.For(context);
        if (state.IsTerminal)
        {
            throw new InvalidOperationException(
                $"Cannot start a new transaction on a terminal DbContext (Outcome={state.Outcome}, Reason={state.TerminalReason}). Create a fresh DbContext.");
        }

        if (state.Phase != TransactionPhase.None)
        {
            throw new InvalidOperationException(
                $"Cannot start a new transaction while DbContext already has transaction phase '{state.Phase}'.");
        }
    }

    private static void BindStartedTransactionNonThrowing(DbContext? context, DbTransaction dbTransaction)
    {
        if (context is null)
        {
            return;
        }

        // A transaction that has just started has no earlier owner, even when the provider hands back
        // the same object it used last time (Npgsql keeps one NpgsqlTransaction per pooled connection).
        TransactionOwners.AddOrUpdate(dbTransaction, new TransactionOwnerRecord(context.ContextId));
        ContextTransactionState.For(context).MarkStartedOrUsed(dbTransaction);
    }

    private static void ValidateAndBindUsedTransaction(DbContext? context, DbTransaction dbTransaction)
    {
        if (context is null)
        {
            return;
        }

        var state = ContextTransactionState.For(context);
        if (state.IsTerminal)
        {
            throw new InvalidOperationException(
                $"Cannot enlist a transaction on a terminal DbContext (Outcome={state.Outcome}, Reason={state.TerminalReason}). Create a fresh DbContext.");
        }

        // Prevent unauthorized replacement of an already-active different transaction.
        if (state.Phase != TransactionPhase.None && !state.IsSameActiveTransaction(dbTransaction))
        {
            throw new InvalidOperationException(
                "Cannot replace an already-active DbTransaction on this DbContext. Dispose this DbContext and create a fresh Unit of Work.");
        }

        // Enforce One DbContext per DbTransaction permanently (using DbContextId = InstanceId + Lease).
        var contextId = context.ContextId;
        var owner = TransactionOwners.GetValue(dbTransaction, _ => new TransactionOwnerRecord(contextId));
        if (owner.OwnerContextId != contextId)
        {
            throw new InvalidOperationException(
                "Sharing a single DbTransaction across multiple DbContexts is prohibited (PLT-109). Use one DbContext per transaction with raw ADO.NET ports (e.g., IAuditTrailWriter).");
        }

        state.MarkStartedOrUsed(dbTransaction);
    }

    private static void ValidateCommitting(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var state = ContextTransactionState.For(context);
        if (state.IsAuditSaveInProgress)
        {
            throw new InvalidOperationException(
                "Cannot commit a transaction while an audited SaveChangesAsync operation is still in progress.");
        }

        if (state.IsTerminal || state.Phase != TransactionPhase.Active)
        {
            throw new InvalidOperationException(
                $"Cannot commit transaction in state (Phase={state.Phase}, Outcome={state.Outcome}, Usability={state.Usability}, Reason={state.TerminalReason}).");
        }

        state.MarkCommittingPreProvider();
    }

    private static void HandleRollingBack(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var state = ContextTransactionState.For(context);
        if (state.IsAuditSaveInProgress)
        {
            throw new InvalidOperationException(
                "Cannot roll back a transaction while an audited SaveChangesAsync operation is still in progress.");
        }

        // Rollback is ALWAYS permitted as a cleanup path even when Terminal / AuditFailed / OutcomeUnknown.
        state.MarkRollingBackPreProvider();
    }

    private static void EnsureNotTerminalForSavepoint(DbContext? context, string operationName)
    {
        if (context is null)
        {
            return;
        }

        var state = ContextTransactionState.For(context);
        if (state.IsTerminal)
        {
            throw new InvalidOperationException(
                $"Cannot execute '{operationName}' on a terminal DbContext (Outcome={state.Outcome}, Reason={state.TerminalReason}).");
        }
    }
}

