namespace Construction.Cost.Core.Domain.Budgets;

/// <summary>
/// A fact raised by the budget aggregate. CST-206 translates these into integration events;
/// CST-201 only raises them, once per approval (test U07).
/// </summary>
public interface IBudgetDomainEvent
{
    Guid BudgetId { get; }
    Guid TenantId { get; }
}

/// <summary>Version 1 was approved: <c>cost.budget.approved.v1</c> once translated.</summary>
public sealed record BudgetApproved(
    Guid BudgetId,
    Guid TenantId,
    Guid ProjectId,
    int Version,
    decimal TotalAmount,
    string Currency) : IBudgetDomainEvent;

/// <summary>Version ≥ 2 was approved: <c>cost.budget.revised.v1</c> once translated.</summary>
public sealed record BudgetRevised(
    Guid BudgetId,
    Guid TenantId,
    Guid ProjectId,
    int Version,
    int PreviousVersion,
    string ChangeReason,
    decimal TotalAmount,
    string Currency) : IBudgetDomainEvent;
