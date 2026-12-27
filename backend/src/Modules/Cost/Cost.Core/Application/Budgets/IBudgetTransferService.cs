using Construction.Cost.Contracts;
using Construction.Kernel;

namespace Construction.Cost.Core.Application.Budgets;

public interface IBudgetTransferService
{
    Task<Result<BudgetTransferDto>> CreateAsync(
        Guid actorId, Guid budgetId, CreateBudgetTransferRequest request,
        uint? expectedRowVersion = null, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<BudgetTransferDto>>> ListAsync(
        Guid budgetId, CancellationToken cancellationToken = default);

    Task<Result<BudgetTransferDto>> GetAsync(
        Guid budgetId, Guid transferId, CancellationToken cancellationToken = default);
}
