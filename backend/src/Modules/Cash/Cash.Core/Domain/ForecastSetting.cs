using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-202 (Spec 10 BR-CSH-06): per-project cash forecast settings.
/// Holds the opening balance for week 1. When no row exists the forecast uses 0 and
/// reports the <c>cash.opening_balance_missing</c> warning.
/// </summary>
public sealed class ForecastSetting
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public decimal OpeningBalanceAmount { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public long RowVersion { get; private set; }

    private ForecastSetting() { }

    public static ForecastSetting Create(
        Guid tenantId,
        Guid projectId,
        decimal openingBalanceAmount,
        Guid createdBy,
        IClock clock)
    {
        ValidateAmount(openingBalanceAmount);
        var now = clock.UtcNow;
        return new ForecastSetting
        {
            Id = Ids.New(),
            TenantId = tenantId,
            ProjectId = projectId,
            OpeningBalanceAmount = openingBalanceAmount,
            CreatedAt = now,
            CreatedBy = createdBy,
            UpdatedAt = now,
            UpdatedBy = createdBy,
            RowVersion = 0
        };
    }

    public void SetOpeningBalance(decimal openingBalanceAmount, Guid updatedBy, IClock clock)
    {
        ValidateAmount(openingBalanceAmount);
        OpeningBalanceAmount = openingBalanceAmount;
        UpdatedAt = clock.UtcNow;
        UpdatedBy = updatedBy;
        RowVersion++;
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount < 0)
            throw new DomainRuleViolation(
                CashErrorCodes.InvalidOpeningBalance,
                CashErrorCodes.English(CashErrorCodes.InvalidOpeningBalance));
    }
}
