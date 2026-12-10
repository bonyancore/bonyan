using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.EarnedValue;

/// <summary>
/// A stored earned-value calculation (BR-CST-36): every input, every result and the formula version,
/// so the figure a manager saw on a date can be explained and rebuilt later. Append-only — there is
/// no update path; a new calculation writes a new row.
/// </summary>
public sealed class EarnedValueSnapshot : ITenantScopedEntity
{
    private EarnedValueSnapshot() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public DateOnly StatusDate { get; private set; }
    public string FormulaVersion { get; private set; } = string.Empty;

    public Guid BudgetId { get; private set; }
    public int BudgetVersion { get; private set; }
    public Guid? BaselineId { get; private set; }
    public int? BaselineVersion { get; private set; }

    public decimal Bac { get; private set; }
    public decimal? PlannedPercent { get; private set; }
    public Guid? ProgressRecordId { get; private set; }
    public int? ProgressVersion { get; private set; }
    public decimal ActualPercent { get; private set; }
    public decimal AccruedCost { get; private set; }

    public decimal? Pv { get; private set; }
    public decimal Ev { get; private set; }
    public decimal Cv { get; private set; }
    public decimal? Sv { get; private set; }
    public decimal? Cpi { get; private set; }
    public decimal? Spi { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? CreatedBy { get; private set; }

    public static EarnedValueSnapshot Create(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        Guid? workPackageId,
        DateOnly statusDate,
        Guid budgetId,
        int budgetVersion,
        decimal bac,
        decimal actualPercent,
        decimal accruedCost,
        ProjectedEarnedValue value,
        Guid? progressRecordId,
        int? progressVersion,
        DateTimeOffset createdAt,
        Guid? createdBy)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (id == Guid.Empty)
        {
            throw new ArgumentException("Snapshot id cannot be empty.", nameof(id));
        }

        if (projectId == Guid.Empty)
        {
            throw new ArgumentException("Snapshot project cannot be empty.", nameof(projectId));
        }

        if (budgetId == Guid.Empty)
        {
            throw new ArgumentException("A snapshot always names the budget it used.", nameof(budgetId));
        }

        if (budgetVersion < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(budgetVersion), budgetVersion, "Budget versions start at 1.");
        }

        tenantId.EnsureValid();

        return new EarnedValueSnapshot
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            WorkPackageId = workPackageId,
            StatusDate = statusDate,
            FormulaVersion = value.FormulaVersion,
            BudgetId = budgetId,
            BudgetVersion = budgetVersion,
            Bac = bac,
            PlannedPercent = value.PlannedPercent,
            ProgressRecordId = progressRecordId,
            ProgressVersion = progressVersion,
            ActualPercent = actualPercent,
            AccruedCost = accruedCost,
            Pv = value.Pv,
            Ev = value.Ev,
            Cv = value.Cv,
            Sv = value.Sv,
            Cpi = value.Cpi,
            Spi = value.Spi,
            CreatedAt = createdAt,
            CreatedBy = createdBy
        };
    }
}
