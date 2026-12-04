using System.Data.Common;
using Construction.Kernel;

namespace Construction.Platform.Contracts;

/// <summary>
/// The platform services the Cost budget needs. Declared by the provider, like
/// <see cref="ICorePlatformGateway"/>, and implemented in <c>Platform.Infrastructure</c>. Every
/// method runs on the caller's connection and transaction, so the budget, its number and its
/// approval instance commit or roll back together (CST-201 decision D-201-6).
/// </summary>
public interface ICostBudgetPlatformGateway
{
    /// <summary>The approval record type registered for budgets (one step, routed by amount).</summary>
    public const string RecordType = "cost.budget";

    /// <summary>Allocates the next <c>BUD-####</c> number inside the caller's transaction.</summary>
    Task<string> AllocateBudgetNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid budgetId,
        CancellationToken cancellationToken = default);

    /// <summary>Creates the approval instance for a submitted budget inside the caller's transaction.</summary>
    Task<Result<Guid>> RequestBudgetApprovalAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid actorId,
        Guid budgetId,
        Guid projectId,
        decimal amount,
        string currency,
        CancellationToken cancellationToken = default);
}
