using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Construction.Persistence.Interceptors;

/// <summary>
/// Blocks all subsequent EF Core database commands (LINQ queries, scalar queries, ExecuteSql*,
/// ExecuteUpdate/ExecuteDelete) once the DbContext's <see cref="ContextTransactionState"/> is
/// terminal or has an Active transaction detached with <c>CurrentTransaction == null</c>.
/// </summary>
public sealed class ContextStateCommandInterceptor : DbCommandInterceptor
{
    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Guard(eventData, "ReaderExecuting");
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Guard(eventData, "ReaderExecutingAsync");
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result)
    {
        Guard(eventData, "ScalarExecuting");
        return base.ScalarExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Guard(eventData, "ScalarExecutingAsync");
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result)
    {
        Guard(eventData, "NonQueryExecuting");
        return base.NonQueryExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Guard(eventData, "NonQueryExecutingAsync");
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    private static void Guard(CommandEventData eventData, string operationName)
    {
        if (eventData.Context is not null)
        {
            ContextTransactionState.For(eventData.Context)
                .EnsureUsableForDatabaseOperation(eventData.Context, operationName);
        }
    }
}

