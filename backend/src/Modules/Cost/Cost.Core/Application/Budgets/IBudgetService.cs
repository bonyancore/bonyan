using Construction.Cost.Contracts;
using Construction.Kernel;

namespace Construction.Cost.Core.Application.Budgets;

/// <summary>
/// Budget use cases (CST-201): create, version, replace lines, remove a line, submit and cancel.
/// Every mutation runs in one transaction that also allocates the <c>BUD</c> number and creates the
/// approval instance (decision D-201-6).
/// </summary>
public interface IBudgetService
{
    Task<Result<IReadOnlyList<BudgetSummaryDto>>> ListAsync(
        Guid projectId, bool includeAmounts, CancellationToken cancellationToken = default);

    Task<Result<BudgetDto>> GetAsync(
        Guid id, bool includeAmounts, CancellationToken cancellationToken = default);
    Task<Result<BudgetDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<BudgetDto>> CreateAsync(
        Guid actorId, CreateBudgetRequest request, CancellationToken cancellationToken = default);

    Task<Result<BudgetDto>> CreateVersionAsync(
        Guid actorId, Guid sourceId, CreateBudgetRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<BudgetDto>> ReplaceLinesAsync(
        Guid id, Guid actorId, uint? expectedRowVersion, BulkBudgetLinesRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<BudgetDto>> RemoveLineAsync(
        Guid id, Guid lineId, uint? expectedRowVersion, CancellationToken cancellationToken = default);

    Task<Result<BudgetDto>> SubmitAsync(
        Guid id, Guid actorId, uint? expectedRowVersion, CancellationToken cancellationToken = default);

    Task<Result<BudgetCompareResultDto>> CompareAsync(
        Guid fromId, Guid toId, bool includeAmounts, CancellationToken cancellationToken = default);

    Task<Result<BudgetDto>> CancelAsync(
        Guid id, uint? expectedRowVersion, CancellationToken cancellationToken = default);
}
