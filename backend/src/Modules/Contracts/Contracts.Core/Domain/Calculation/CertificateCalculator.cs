using System.Text.Json;
using Construction.Contracts.Contracts;
using Construction.Kernel;

namespace Construction.Contracts.Core.Domain.Calculation;

/// <summary>
/// Pure, stateless, zero-I/O payment application &amp; certificate calculator implementing Spec 09 §6.2
/// formula <c>CC-CERT-1</c> (BR-CON-08, BR-CON-09, BR-CON-10, BR-CON-11, BR-X-10).
/// </summary>
public static class CertificateCalculator
{
    public const string FormulaVersion = "CC-CERT-1";
    public const int LineAmountDecimals = 4;

    private static readonly JsonSerializerOptions SnapshotJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static Result<CertificateLineValuation> CalculateLine(CertificateLineInput input)
    {
        if (input is null
            || string.IsNullOrWhiteSpace(input.UnitCode)
            || input.Rate < 0m
            || input.BoqQty < 0m)
        {
            return Result.Failure<CertificateLineValuation>(InvalidInput());
        }

        var prevQty = new Quantity(input.PreviousQty, input.UnitCode);
        var currQty = new Quantity(input.CurrentQty, input.UnitCode);
        var cumQty = prevQty + currQty;

        var previousAmount = RoundAwayFromZero(prevQty.Amount * input.Rate, LineAmountDecimals);
        var currentAmount = RoundAwayFromZero(currQty.Amount * input.Rate, LineAmountDecimals);
        var cumulativeAmount = RoundAwayFromZero(cumQty.Amount * input.Rate, LineAmountDecimals);

        return Result.Success(new CertificateLineValuation(
            input.BoqItemId,
            cumQty.Unit,
            prevQty.Amount,
            currQty.Amount,
            cumQty.Amount,
            input.Rate,
            previousAmount,
            currentAmount,
            cumulativeAmount,
            input.BoqQty,
            cumQty.Amount > input.BoqQty));
    }

    /// <summary>
    /// Sums 4-decimal line <c>CurrentAmount</c> values and rounds once at the end of summation (BR-CON-09).
    /// </summary>
    public static Result<decimal> ComputePeriodWorkTotal(
        IEnumerable<CertificateLineValuation> lines,
        int roundingScale = 0)
    {
        if (lines is null || roundingScale is < 0 or > 4)
        {
            return Result.Failure<decimal>(InvalidInput());
        }

        var sum = 0m;
        foreach (var line in lines)
        {
            if (line is null)
            {
                return Result.Failure<decimal>(InvalidInput());
            }

            sum += line.CurrentAmount;
        }

        return Result.Success(RoundAwayFromZero(sum, roundingScale));
    }

    /// <summary>
    /// Computes remaining retention cap per BR-CON-11; returns <see langword="null"/> when uncapped.
    /// </summary>
    public static Result<decimal?> ComputeRetentionCapRemaining(
        decimal currentContractValue,
        decimal? retentionCapPct,
        decimal retentionHeldToDate,
        int roundingScale = 0)
    {
        if (currentContractValue < 0m
            || retentionHeldToDate < 0m
            || roundingScale is < 0 or > 4
            || (retentionCapPct.HasValue && retentionCapPct.Value is < 0m or > 100m))
        {
            return Result.Failure<decimal?>(InvalidInput());
        }

        if (!retentionCapPct.HasValue)
        {
            return Result.Success<decimal?>(null);
        }

        var maxRetention = RoundAwayFromZero(currentContractValue * retentionCapPct.Value / 100m, roundingScale);
        var remaining = Math.Max(0m, maxRetention - retentionHeldToDate);
        return Result.Success<decimal?>(remaining);
    }

    public static Result<CertificateCalculationResult> Calculate(CertificateCalculationInput input)
    {
        if (input is null
            || input.RoundingScale is < 0 or > 4
            || input.AdvanceRecoveryPct is < 0m or > 100m
            || input.RetentionPct is < 0m or > 100m
            || input.VatRatePct is < 0m or > 100m
            || input.AdvanceOutstanding < 0m
            || (input.RetentionCapRemaining.HasValue && input.RetentionCapRemaining.Value < 0m)
            || input.DeductionsTotal < 0m
            || string.IsNullOrWhiteSpace(input.Currency))
        {
            return Result.Failure<CertificateCalculationResult>(InvalidInput());
        }

        var trimmedCurrency = input.Currency.Trim();
        if (trimmedCurrency.Length != 3)
        {
            return Result.Failure<CertificateCalculationResult>(InvalidInput());
        }

        var normalizedCurrency = new Money(0m, trimmedCurrency).Currency;
        var normalizedInput = input with { Currency = normalizedCurrency };

        // BR-CON-08 step 1: gross = period_work_total + variation_total
        var gross = normalizedInput.PeriodWorkTotal + normalizedInput.VariationTotal;

        // BR-CON-08 step 2: advance_recovery = min(round(gross * advance_recovery_pct / 100), advance_outstanding), 0 when gross <= 0
        var advanceRecovery = gross <= 0m
            ? 0m
            : Math.Min(
                RoundMoney(gross * normalizedInput.AdvanceRecoveryPct / 100m, normalizedInput.RoundingScale, normalizedCurrency),
                normalizedInput.AdvanceOutstanding);

        // BR-CON-08 step 3: retention = min(round(gross * retention_pct / 100), retention_cap_remaining ?? +inf), 0 when gross <= 0
        var rawRetention = gross <= 0m
            ? 0m
            : RoundMoney(gross * normalizedInput.RetentionPct / 100m, normalizedInput.RoundingScale, normalizedCurrency);
        var retention = normalizedInput.RetentionCapRemaining.HasValue
            ? Math.Min(rawRetention, normalizedInput.RetentionCapRemaining.Value)
            : rawRetention;

        // BR-CON-08 step 4: net = gross - advance_recovery - retention - deductions_total
        var net = gross - advanceRecovery - retention - normalizedInput.DeductionsTotal;

        // BR-CON-08 step 5: vat = round(net * vat_rate_pct / 100) on net after recoveries, 0 when net <= 0
        var vat = net <= 0m
            ? 0m
            : RoundMoney(net * normalizedInput.VatRatePct / 100m, normalizedInput.RoundingScale, normalizedCurrency);

        // BR-CON-08 step 6: payable = net + vat
        var payable = net + vat;

        var calcInputsJson = JsonSerializer.Serialize(normalizedInput, SnapshotJsonOptions);

        return Result.Success(new CertificateCalculationResult(
            normalizedInput.PeriodWorkTotal,
            normalizedInput.VariationTotal,
            gross,
            advanceRecovery,
            retention,
            normalizedInput.DeductionsTotal,
            net,
            vat,
            payable,
            normalizedCurrency,
            normalizedInput.RoundingScale,
            FormulaVersion,
            calcInputsJson));
    }

    public static Result<CertificateCalculationResult> RecalculateFromSnapshot(
        string calcInputsJson,
        string formulaVersion)
    {
        if (!string.Equals(formulaVersion, FormulaVersion, StringComparison.Ordinal))
        {
            return Result.Failure<CertificateCalculationResult>(Error.Validation(
                ContractsErrorCodes.CalcFormulaUnsupported,
                ContractsErrorCodes.English(ContractsErrorCodes.CalcFormulaUnsupported)));
        }

        if (string.IsNullOrWhiteSpace(calcInputsJson))
        {
            return Result.Failure<CertificateCalculationResult>(SnapshotInvalid());
        }

        try
        {
            var input = JsonSerializer.Deserialize<CertificateCalculationInput>(calcInputsJson, SnapshotJsonOptions);
            if (input is null)
            {
                return Result.Failure<CertificateCalculationResult>(SnapshotInvalid());
            }

            return Calculate(input);
        }
        catch (JsonException)
        {
            return Result.Failure<CertificateCalculationResult>(SnapshotInvalid());
        }
    }

    public static Result<CertificationDifference> ComputeCertificationDifference(
        CertificateCalculationResult submitted,
        CertificateCalculationResult certified)
    {
        if (submitted is null
            || certified is null
            || !string.Equals(submitted.Currency, certified.Currency, StringComparison.Ordinal))
        {
            return Result.Failure<CertificationDifference>(InvalidInput());
        }

        return Result.Success(new CertificationDifference(
            submitted.Gross - certified.Gross,
            submitted.AdvanceRecovery - certified.AdvanceRecovery,
            submitted.Retention - certified.Retention,
            submitted.DeductionsTotal - certified.DeductionsTotal,
            submitted.Net - certified.Net,
            submitted.Vat - certified.Vat,
            submitted.Payable - certified.Payable));
    }

    private static decimal RoundMoney(decimal amount, int decimals, string currency) =>
        new Money(amount, currency).Round(decimals).Amount;

    private static decimal RoundAwayFromZero(decimal value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);

    private static Error InvalidInput() =>
        Error.Validation(
            ContractsErrorCodes.CalcInvalidInput,
            ContractsErrorCodes.English(ContractsErrorCodes.CalcInvalidInput));

    private static Error SnapshotInvalid() =>
        Error.Validation(
            ContractsErrorCodes.CalcSnapshotInvalid,
            ContractsErrorCodes.English(ContractsErrorCodes.CalcSnapshotInvalid));
}

