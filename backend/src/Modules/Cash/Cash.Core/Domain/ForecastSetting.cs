using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-202 (Spec 10 BR-CSH-06): per-project cash forecast settings.
/// Holds the opening balance for week 1, its ISO currency and the balance date.
/// When no row exists the forecast uses 0 and reports the <c>cash.opening_balance_missing</c> warning.
/// </summary>
public sealed class ForecastSetting
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public decimal OpeningBalanceAmount { get; private set; }
    public string Currency { get; private set; } = "SAR";
    public DateOnly OpeningBalanceDate { get; private set; }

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
        string currency,
        DateOnly openingBalanceDate,
        Guid createdBy,
        IClock clock)
    {
        ValidateAmount(openingBalanceAmount);
        var normalizedCurrency = NormalizeCurrency(currency);
        ValidateDate(openingBalanceDate, clock);
        var now = clock.UtcNow;
        return new ForecastSetting
        {
            Id = Ids.New(),
            TenantId = tenantId,
            ProjectId = projectId,
            OpeningBalanceAmount = openingBalanceAmount,
            Currency = normalizedCurrency,
            OpeningBalanceDate = openingBalanceDate,
            CreatedAt = now,
            CreatedBy = createdBy,
            UpdatedAt = now,
            UpdatedBy = createdBy,
            RowVersion = 0
        };
    }

    public void SetOpeningBalance(
        decimal openingBalanceAmount,
        string currency,
        DateOnly openingBalanceDate,
        Guid updatedBy,
        IClock clock)
    {
        ValidateAmount(openingBalanceAmount);
        var normalizedCurrency = NormalizeCurrency(currency);
        ValidateDate(openingBalanceDate, clock);
        OpeningBalanceAmount = openingBalanceAmount;
        Currency = normalizedCurrency;
        OpeningBalanceDate = openingBalanceDate;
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

    private static string NormalizeCurrency(string? currency)
    {
        var normalized = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(c => c is >= 'A' and <= 'Z'))
            throw new DomainRuleViolation(
                CashErrorCodes.InvalidOpeningBalanceCurrency,
                CashErrorCodes.English(CashErrorCodes.InvalidOpeningBalanceCurrency));
        return normalized;
    }

    private static void ValidateDate(DateOnly date, IClock clock)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        if (date == default || date > today)
            throw new DomainRuleViolation(
                CashErrorCodes.InvalidOpeningBalanceDate,
                CashErrorCodes.English(CashErrorCodes.InvalidOpeningBalanceDate));
    }
}
