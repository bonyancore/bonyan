using Construction.Cost.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Contracts;

/// <summary>
/// An approved contract variation recorded as a budget revision proposal for the project's current
/// budget. Per the Contracts event contract this is never an automatic cost ledger posting and never
/// changes the frozen approved budget: it waits for the normal budget revision workflow.
/// </summary>
public sealed class CostBudgetRevisionProposal : ITenantScopedEntity
{
    public const string PendingStatus = "pending";

    private CostBudgetRevisionProposal() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid BudgetId { get; private set; }
    public Guid ContractId { get; private set; }
    public Guid VariationOrderId { get; private set; }
    public string VariationNumber { get; private set; } = string.Empty;
    public string VariationType { get; private set; } = string.Empty;
    public decimal ApprovedAmount { get; private set; }
    public string Currency { get; private set; } = "SAR";
    public int? TimeImpactDays { get; private set; }
    public Guid? BoqItemId { get; private set; }
    public Guid ApprovedBy { get; private set; }
    public DateTimeOffset ApprovedAt { get; private set; }
    public string Status { get; private set; } = PendingStatus;
    public Guid SourceEventId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static CostBudgetRevisionProposal Create(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        Guid budgetId,
        Guid contractId,
        Guid variationOrderId,
        string variationNumber,
        string variationType,
        decimal approvedAmount,
        string currency,
        int? timeImpactDays,
        Guid? boqItemId,
        Guid approvedBy,
        DateTimeOffset approvedAt,
        Guid sourceEventId,
        DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Budget revision proposal id cannot be empty.", nameof(id));
        }

        tenantId.EnsureValid();

        if (projectId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.BudgetProjectRequired);
        }

        if (budgetId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.BudgetNotFound);
        }

        if (contractId == Guid.Empty || variationOrderId == Guid.Empty || approvedBy == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (sourceEventId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (string.IsNullOrWhiteSpace(variationNumber) || variationNumber.Trim().Length > 64)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        var type = ContractsCostRules.NormalizeVariationType(variationType);
        var amount = ContractsCostRules.Round4(approvedAmount);

        // An approved variation carries its signed value: addition positive, omission negative.
        if ((type == "addition" && amount <= 0m) || (type == "omission" && amount >= 0m))
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        return new CostBudgetRevisionProposal
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            BudgetId = budgetId,
            ContractId = contractId,
            VariationOrderId = variationOrderId,
            VariationNumber = variationNumber.Trim(),
            VariationType = type,
            ApprovedAmount = amount,
            Currency = ContractsCostRules.NormalizeCurrency(currency),
            TimeImpactDays = timeImpactDays,
            BoqItemId = boqItemId == Guid.Empty ? null : boqItemId,
            ApprovedBy = approvedBy,
            ApprovedAt = approvedAt,
            Status = PendingStatus,
            SourceEventId = sourceEventId,
            CreatedAt = createdAt
        };
    }
}
