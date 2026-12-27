using Construction.Cost.Contracts;
using Construction.Cost.Core.Application.Budgets;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Cost.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Budgets;

internal sealed class BudgetTransferService(
    CostDbContext db,
    ITenantContext tenantContext,
    IClock clock) : IBudgetTransferService
{
    public async Task<Result<BudgetTransferDto>> CreateAsync(
        Guid actorId, Guid budgetId, CreateBudgetTransferRequest request, uint? expectedRowVersion = null,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.Lines is null || request.Lines.Count == 0)
        {
            return Result.Failure<BudgetTransferDto>(Error.Validation(
                CostErrorCodes.TransferUnbalanced, "cost.error.budget_transfer_unbalanced"));
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<BudgetTransferDto>(Error.Validation(
                CostErrorCodes.TransferReasonRequired, "cost.error.budget_transfer_reason_required"));
        }

        if (request.Lines.Select(l => l.BudgetLineId).Distinct().Count() != request.Lines.Count)
        {
            return Result.Failure<BudgetTransferDto>(Error.Validation(
                CostErrorCodes.TransferDuplicateLine, "cost.error.budget_transfer_duplicate_line"));
        }

        var budget = await db.Budgets
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == budgetId, cancellationToken)
            .ConfigureAwait(false);

        if (budget is null)
        {
            return Result.Failure<BudgetTransferDto>(Error.NotFound(
                CostErrorCodes.BudgetNotFound, "cost.error.budget_not_found"));
        }

        if (expectedRowVersion is { } expected && budget.RowVersion != expected)
        {
            return Result.Failure<BudgetTransferDto>(Error.PreconditionFailed(
                "platform.precondition_failed", "platform.error.precondition_failed"));
        }

        if (budget.Status != BudgetStatus.Draft)
        {
            return Result.Failure<BudgetTransferDto>(Error.Conflict(
                CostErrorCodes.TransferBudgetNotEditable, "cost.error.budget_transfer_budget_not_editable"));
        }

        var sum = request.Lines.Sum(l => l.DeltaAmount);
        if (sum != 0m)
        {
            return Result.Failure<BudgetTransferDto>(Error.Validation(
                CostErrorCodes.TransferUnbalanced, "cost.error.budget_transfer_unbalanced"));
        }

        if (request.Lines.Any(l => l.DeltaAmount == 0m))
        {
            return Result.Failure<BudgetTransferDto>(Error.Validation(
                CostErrorCodes.TransferInvalidAmount, "cost.error.budget_transfer_invalid_amount"));
        }

        var lineById = budget.Lines.ToDictionary(l => l.Id);
        foreach (var input in request.Lines)
        {
            if (!lineById.ContainsKey(input.BudgetLineId))
            {
                return Result.Failure<BudgetTransferDto>(Error.NotFound(
                    CostErrorCodes.TransferLineNotFound, "cost.error.budget_transfer_line_not_found"));
            }
        }

        var tenant = tenantContext.Current;
        var transferId = Guid.CreateVersion7();
        var transferLines = request.Lines
            .Select(i => CostBudgetTransferLine.Create(Guid.CreateVersion7(), transferId, i.BudgetLineId, i.DeltaAmount))
            .ToList();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var newLines = budget.Lines.ToList();
            var lineMap = newLines.ToDictionary(l => l.Id);

            foreach (var input in request.Lines)
            {
                var line = lineMap[input.BudgetLineId];
                var newOther = BudgetMath.Round4(line.Other + input.DeltaAmount);
                if (newOther < 0m)
                {
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    return Result.Failure<BudgetTransferDto>(Error.Validation(
                        CostErrorCodes.TransferInsufficientLine, "cost.error.budget_transfer_insufficient_line"));
                }

                var replacement = CostBudgetLine.Create(
                    line.Id,
                    tenant,
                    budget.Id,
                    line.WorkPackageId,
                    line.CostCodeId,
                    line.Material,
                    line.Labour,
                    line.Subcontract,
                    line.Equipment,
                    newOther,
                    line.BudgetQty,
                    line.BudgetUnitRate,
                    line.UnitCode,
                    line.ReferenceStatus);

                var idx = newLines.FindIndex(l => l.Id == line.Id);
                newLines[idx] = replacement;
            }

            try
            {
                budget.ReplaceLines(newLines);
            }
            catch (DomainRuleViolation violation)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<BudgetTransferDto>(FromDomain(violation));
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            var transfer = CostBudgetTransfer.Create(
                transferId,
                tenant,
                budget.ProjectId,
                budget.Id,
                request.Reason,
                actorId,
                clock.UtcNow,
                transferLines);

            transfer.AddLines(transferLines);

            db.Set<CostBudgetTransfer>().Add(transfer);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return Result.Success(ToDto(transfer));
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    public async Task<Result<IReadOnlyList<BudgetTransferDto>>> ListAsync(
        Guid budgetId, CancellationToken cancellationToken = default)
    {
        var transfers = await db.Set<CostBudgetTransfer>()
            .AsNoTracking()
            .Include(t => t.Lines)
            .Where(t => t.BudgetId == budgetId)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<BudgetTransferDto>>(
            transfers.Select(ToDto).ToList());
    }

    public async Task<Result<BudgetTransferDto>> GetAsync(
        Guid budgetId, Guid transferId, CancellationToken cancellationToken = default)
    {
        var transfer = await db.Set<CostBudgetTransfer>()
            .AsNoTracking()
            .Include(t => t.Lines)
            .FirstOrDefaultAsync(t => t.Id == transferId && t.BudgetId == budgetId, cancellationToken)
            .ConfigureAwait(false);

        if (transfer is null)
        {
            return Result.Failure<BudgetTransferDto>(Error.NotFound(
                CostErrorCodes.TransferNotFound, "cost.error.budget_transfer_not_found"));
        }

        return Result.Success(ToDto(transfer));
    }

    private static BudgetTransferDto ToDto(CostBudgetTransfer t) => new(
        t.Id,
        t.BudgetId,
        t.ProjectId,
        t.Reason,
        t.CreatedBy ?? Guid.Empty,
        new DateTimeOffset(DateTime.SpecifyKind(t.CreatedAt, DateTimeKind.Utc)),
        t.Lines.Select(l => new BudgetTransferLineDto(l.Id, l.BudgetLineId, l.DeltaAmount)).ToList());

    private static Error FromDomain(DomainRuleViolation violation) =>
        Error.Validation(violation.Code, "cost.error." + violation.Code.Split('.').Last());
}
