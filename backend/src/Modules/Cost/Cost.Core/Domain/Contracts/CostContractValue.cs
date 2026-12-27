using Construction.Cost.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Contracts;

/// <summary>
/// Cost's read copy of the client contract value from <c>contracts.contract.signed.v1</c>. Approved
/// variations stay as revision proposals in Cost; this row is the signed original contract value
/// that later margin and variance figures start from.
/// </summary>
public sealed class CostContractValue : ITenantScopedEntity
{
    private CostContractValue() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ContractId { get; private set; }
    public Guid ContractVersionId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ClientPartyId { get; private set; }
    public string ContractNumber { get; private set; } = string.Empty;
    public string ContractType { get; private set; } = string.Empty;
    public string Currency { get; private set; } = "SAR";
    public decimal ContractValue { get; private set; }
    public decimal BoqTotal { get; private set; }
    public decimal RetentionPct { get; private set; }
    public decimal AdvancePct { get; private set; }
    public decimal AdvanceRecoveryPct { get; private set; }
    public decimal VatRatePct { get; private set; }
    public int PaymentTermsDays { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly CompletionDate { get; private set; }
    public DateOnly SignedDate { get; private set; }
    public Guid SourceEventId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static CostContractValue Create(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        Guid contractId,
        Guid contractVersionId,
        Guid clientPartyId,
        string contractNumber,
        string contractType,
        string currency,
        decimal contractValue,
        decimal boqTotal,
        decimal retentionPct,
        decimal advancePct,
        decimal advanceRecoveryPct,
        decimal vatRatePct,
        int paymentTermsDays,
        DateOnly startDate,
        DateOnly completionDate,
        DateOnly signedDate,
        Guid sourceEventId,
        DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Contract value id cannot be empty.", nameof(id));
        }

        tenantId.EnsureValid();

        if (projectId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.BudgetProjectRequired);
        }

        if (contractId == Guid.Empty || contractVersionId == Guid.Empty || clientPartyId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (sourceEventId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (string.IsNullOrWhiteSpace(contractNumber) || contractNumber.Trim().Length > 64)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (string.IsNullOrWhiteSpace(contractType) || contractType.Trim().Length > 32)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        var value = ContractsCostRules.Round4(contractValue);
        var boq = ContractsCostRules.Round4(boqTotal);

        if (value < 0m || boq < 0m)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (IsPercentInvalid(retentionPct) || IsPercentInvalid(advancePct)
            || IsPercentInvalid(advanceRecoveryPct) || IsPercentInvalid(vatRatePct))
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (paymentTermsDays < 0 || completionDate < startDate)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        return new CostContractValue
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            ContractId = contractId,
            ContractVersionId = contractVersionId,
            ClientPartyId = clientPartyId,
            ContractNumber = contractNumber.Trim(),
            ContractType = contractType.Trim().ToLowerInvariant(),
            Currency = ContractsCostRules.NormalizeCurrency(currency),
            ContractValue = value,
            BoqTotal = boq,
            RetentionPct = ContractsCostRules.Round4(retentionPct),
            AdvancePct = ContractsCostRules.Round4(advancePct),
            AdvanceRecoveryPct = ContractsCostRules.Round4(advanceRecoveryPct),
            VatRatePct = ContractsCostRules.Round4(vatRatePct),
            PaymentTermsDays = paymentTermsDays,
            StartDate = startDate,
            CompletionDate = completionDate,
            SignedDate = signedDate,
            SourceEventId = sourceEventId,
            CreatedAt = createdAt
        };
    }

    private static bool IsPercentInvalid(decimal value) => value < 0m || value > 100m;
}
