using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;

namespace Construction.Persistence.Interceptors;

public enum TransactionPhase
{
    None = 0,
    Active = 1,
    CommittingPreProvider = 2,
    CommitSucceeded = 3,
    RollingBackPreProvider = 4,
    RollbackSucceeded = 5
}

public enum TransactionOutcome
{
    None = 0,
    Active = 1,
    Uncommitted = 2,
    Committed = 3,
    RolledBack = 4,
    OutcomeUnknown = 5
}

public enum ContextUsability
{
    Usable = 0,
    Terminal = 1
}

/// <summary>
/// Per-<see cref="DbContext"/> transaction lifecycle state implementing the monotonic PLT-109
/// outcome model and fail-closed terminal usability rules.
/// </summary>
public sealed class ContextTransactionState
{
    private static readonly ConditionalWeakTable<DbContext, ContextTransactionState> NonModuleStates = new();

    private readonly object _sync = new();

    private TransactionPhase _phase = TransactionPhase.None;
    private TransactionOutcome _outcome = TransactionOutcome.None;
    private ContextUsability _usability = ContextUsability.Usable;
    private bool _auditFailed;
    private int _auditSaveInProgress;
    private string? _terminalReason;
    private WeakReference<DbTransaction>? _activeDbTransaction;

    public static ContextTransactionState For(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context is ModuleDbContext moduleDb
            ? moduleDb.TransactionState
            : NonModuleStates.GetOrCreateValue(context);
    }

    public TransactionPhase Phase
    {
        get { lock (_sync) return _phase; }
    }

    public TransactionOutcome Outcome
    {
        get { lock (_sync) return _outcome; }
    }

    public ContextUsability Usability
    {
        get { lock (_sync) return _usability; }
    }

    public bool IsTerminal
    {
        get { lock (_sync) return _usability == ContextUsability.Terminal; }
    }

    public bool AuditFailed
    {
        get { lock (_sync) return _auditFailed; }
    }

    public string? TerminalReason
    {
        get { lock (_sync) return _terminalReason; }
    }

    public bool IsAuditSaveInProgress => Volatile.Read(ref _auditSaveInProgress) == 1;

    public void EnterAuditSave() => Interlocked.Exchange(ref _auditSaveInProgress, 1);

    public void ExitAuditSave() => Interlocked.Exchange(ref _auditSaveInProgress, 0);

    public void MarkStartedOrUsed(DbTransaction dbTransaction)
    {
        lock (_sync)
        {
            _phase = TransactionPhase.Active;
            if (_outcome == TransactionOutcome.None)
            {
                _outcome = TransactionOutcome.Active;
            }

            _activeDbTransaction = new WeakReference<DbTransaction>(dbTransaction);
        }
    }

    public bool IsSameActiveTransaction(DbTransaction candidate)
    {
        lock (_sync)
        {
            return _activeDbTransaction is not null
                && _activeDbTransaction.TryGetTarget(out var current)
                && ReferenceEquals(current, candidate);
        }
    }

    public void MarkCommittingPreProvider()
    {
        lock (_sync)
        {
            _phase = TransactionPhase.CommittingPreProvider;
        }
    }

    public void MarkCommitSucceeded()
    {
        lock (_sync)
        {
            _phase = TransactionPhase.CommitSucceeded;
            if (!IsTerminalOutcome(_outcome))
            {
                _outcome = TransactionOutcome.Committed;
            }

            _activeDbTransaction = null;
        }
    }

    public void MarkRollingBackPreProvider()
    {
        lock (_sync)
        {
            _phase = TransactionPhase.RollingBackPreProvider;
        }
    }

    public void MarkRollbackSucceeded()
    {
        lock (_sync)
        {
            _phase = TransactionPhase.RollbackSucceeded;
            if (!IsTerminalOutcome(_outcome))
            {
                _outcome = TransactionOutcome.RolledBack;
            }

            _activeDbTransaction = null;
        }
    }

    /// <summary>
    /// Called by <see cref="AuditLogSaveChangesInterceptor"/> when audit persistence fails in
    /// <c>SavedChangesAsync</c>. Immediately marks the DbContext terminal and blocks Commit/SQL,
    /// while leaving <see cref="Outcome"/> unconfirmed until the owner's rollback completes.
    /// </summary>
    public void MarkAuditWriteFailed(string reason)
    {
        lock (_sync)
        {
            _auditFailed = true;
            _usability = ContextUsability.Terminal;
            _terminalReason ??= reason;
        }
    }

    public void MarkTerminalUncommitted(string reason)
    {
        lock (_sync)
        {
            if (!IsTerminalOutcome(_outcome))
            {
                _outcome = TransactionOutcome.Uncommitted;
            }

            _usability = ContextUsability.Terminal;
            _terminalReason ??= reason;
        }
    }

    public void MarkTerminalOutcomeUnknown(string reason)
    {
        lock (_sync)
        {
            if (!IsTerminalOutcome(_outcome))
            {
                _outcome = TransactionOutcome.OutcomeUnknown;
            }

            _usability = ContextUsability.Terminal;
            _terminalReason ??= reason;
        }
    }

    public void RecordTransactionFailure(string? action, Exception exception, bool soleLifecycleInvariantHolds)
    {
        lock (_sync)
        {
            _usability = ContextUsability.Terminal;

            // Monotonic terminal outcomes (Committed, RolledBack, OutcomeUnknown) are NEVER overwritten.
            if (IsTerminalOutcome(_outcome))
            {
                return;
            }

            if (string.Equals(action, "Commit", StringComparison.OrdinalIgnoreCase))
            {
                if (_phase == TransactionPhase.CommitSucceeded)
                {
                    _outcome = TransactionOutcome.Committed;
                    _terminalReason ??= "Transaction committed before post-commit callback failure.";
                    return;
                }

                if (_phase == TransactionPhase.Active)
                {
                    _outcome = TransactionOutcome.Uncommitted;
                    _terminalReason ??= "Commit rejected before provider commit invocation.";
                    return;
                }

                if (_phase == TransactionPhase.CommittingPreProvider
                    && soleLifecycleInvariantHolds
                    && IsDefinitivePostgresServerError(exception))
                {
                    _outcome = TransactionOutcome.Uncommitted;
                    _terminalReason ??= "Provider commit rejected by PostgreSQL server error.";
                    return;
                }

                _outcome = TransactionOutcome.OutcomeUnknown;
                _terminalReason ??= "Commit outcome is unknown after failure.";
                return;
            }

            if (string.Equals(action, "Rollback", StringComparison.OrdinalIgnoreCase))
            {
                if (_phase == TransactionPhase.RollbackSucceeded)
                {
                    _outcome = TransactionOutcome.RolledBack;
                    _terminalReason ??= "Transaction rolled back before post-rollback callback failure.";
                    return;
                }

                if (_auditFailed)
                {
                    _outcome = TransactionOutcome.OutcomeUnknown;
                    _terminalReason ??= "Rollback failed after audit failure; outcome unknown.";
                    return;
                }

                // Known uncommitted transaction whose rollback command failed: never committed.
                _outcome = TransactionOutcome.Uncommitted;
                _terminalReason ??= "Rollback failed on known uncommitted transaction.";
                return;
            }

            // Savepoint or Begin failure: transaction never committed.
            _outcome = TransactionOutcome.Uncommitted;
            _terminalReason ??= $"Transaction operation '{action}' failed.";
        }
    }

    /// <summary>
    /// Validates whether normal EF database operations (SaveChanges, LINQ queries, ExecuteSql*)
    /// may proceed on this DbContext. Throws <see cref="InvalidOperationException"/> if terminal
    /// or if an Active transaction was detached without a confirmed outcome.
    /// </summary>
    public void EnsureUsableForDatabaseOperation(DbContext context, string operationName)
    {
        lock (_sync)
        {
            if (_usability == ContextUsability.Terminal)
            {
                throw new InvalidOperationException(
                    $"Cannot execute '{operationName}' on a terminal DbContext (Outcome={_outcome}, Reason={_terminalReason}). Dispose this DbContext and create a fresh Unit of Work.");
            }

            if (_phase == TransactionPhase.Active && context.Database.CurrentTransaction is null)
            {
                if (!IsTerminalOutcome(_outcome))
                {
                    _outcome = TransactionOutcome.OutcomeUnknown;
                }

                _usability = ContextUsability.Terminal;
                _terminalReason ??= "Active transaction detached or failed during TransactionStarted with CurrentTransaction == null.";
                throw new InvalidOperationException(
                    $"Cannot execute '{operationName}': DbContext has an Active transaction state with CurrentTransaction == null (Outcome={_outcome}). Dispose this DbContext and create a fresh Unit of Work.");
            }
        }
    }

    private static bool IsTerminalOutcome(TransactionOutcome outcome) =>
        outcome is TransactionOutcome.Committed
            or TransactionOutcome.RolledBack
            or TransactionOutcome.OutcomeUnknown;

    private static bool IsDefinitivePostgresServerError(Exception exception) =>
        string.Equals(exception.GetType().FullName, "Npgsql.PostgresException", StringComparison.Ordinal);
}

