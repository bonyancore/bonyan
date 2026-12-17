using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Per-version retention release stage rule (<c>contracts.contract_retention_release_rules</c>, Spec 09 §4.5).
/// </summary>
public sealed class ContractRetentionReleaseRule : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private ContractRetentionReleaseRule() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ContractVersionId { get; private set; }
    public RetentionReleaseStage Stage { get; private set; }
    public decimal ReleasePctOfHeld { get; private set; }
    public bool RequiresNoOpenCriticalPunch { get; private set; }
    public int? DlpMonthsAfter { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Result<ContractRetentionReleaseRule> Create(
        TenantId tenantId,
        Guid contractVersionId,
        RetentionReleaseStage stage,
        decimal releasePctOfHeld,
        bool requiresNoOpenCriticalPunch,
        int? dlpMonthsAfter,
        Guid actorId,
        DateTimeOffset now)
    {
        if (releasePctOfHeld is <= 0m or > 100m)
        {
            return Result.Failure<ContractRetentionReleaseRule>(Error.Validation(
                ContractsErrorCodes.RetentionRuleInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.RetentionRuleInvalid)));
        }

        if (stage == RetentionReleaseStage.AfterDlp)
        {
            if (dlpMonthsAfter is null or <= 0)
            {
                return Result.Failure<ContractRetentionReleaseRule>(Error.Validation(
                    ContractsErrorCodes.RetentionRuleInvalid,
                    ContractsErrorCodes.English(ContractsErrorCodes.RetentionRuleInvalid)));
            }
        }
        else if (dlpMonthsAfter is not null)
        {
            return Result.Failure<ContractRetentionReleaseRule>(Error.Validation(
                ContractsErrorCodes.RetentionRuleInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.RetentionRuleInvalid)));
        }

        return Result.Success(new ContractRetentionReleaseRule
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ContractVersionId = contractVersionId,
            Stage = stage,
            ReleasePctOfHeld = Math.Round(releasePctOfHeld, 4, MidpointRounding.AwayFromZero),
            RequiresNoOpenCriticalPunch = requiresNoOpenCriticalPunch,
            DlpMonthsAfter = dlpMonthsAfter,
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        });
    }

    public ContractRetentionReleaseRule CloneForVersion(
        Guid newContractVersionId,
        Guid actorId,
        DateTimeOffset now) => new()
        {
            Id = Guid.NewGuid(),
            TenantId = TenantId,
            ContractVersionId = newContractVersionId,
            Stage = Stage,
            ReleasePctOfHeld = ReleasePctOfHeld,
            RequiresNoOpenCriticalPunch = RequiresNoOpenCriticalPunch,
            DlpMonthsAfter = DlpMonthsAfter,
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        };
}
