using System.Text.Json.Serialization;
using Construction.Kernel;

namespace Construction.Contracts.Core.Domain.Calculation;

/// <summary>
/// Input for valuing a single BOQ measurement line (Spec 09 §4.13, BR-CON-09).
/// </summary>
public sealed record CertificateLineInput(
    Guid BoqItemId,
    string UnitCode,
    decimal PreviousQty,
    decimal CurrentQty,
    decimal Rate,
    decimal BoqQty);

/// <summary>
/// Valued BOQ measurement line with 4-decimal line amounts and over-BOQ flag (Spec 09 §4.13, BR-CON-09).
/// </summary>
public sealed record CertificateLineValuation(
    Guid BoqItemId,
    string UnitCode,
    decimal PreviousQty,
    decimal CurrentQty,
    decimal CumulativeQty,
    decimal Rate,
    decimal PreviousAmount,
    decimal CurrentAmount,
    decimal CumulativeAmount,
    decimal BoqQty,
    bool OverBoq);

/// <summary>
/// Immutable, serializable input snapshot for <see cref="CertificateCalculator"/> (Spec 09 §6.2, BR-CON-08, BR-X-10).
/// </summary>
public sealed record CertificateCalculationInput(
    decimal PeriodWorkTotal,
    decimal VariationTotal,
    decimal AdvanceRecoveryPct,
    decimal AdvanceOutstanding,
    decimal RetentionPct,
    decimal? RetentionCapRemaining,
    decimal DeductionsTotal,
    decimal VatRatePct,
    int RoundingScale = 0,
    string Currency = Money.DefaultCurrency);

/// <summary>
/// Deterministic output of <see cref="CertificateCalculator"/> under formula <c>CC-CERT-1</c> (Spec 09 §6.2).
/// </summary>
public sealed record CertificateCalculationResult(
    decimal PeriodWorkTotal,
    decimal VariationTotal,
    decimal Gross,
    decimal AdvanceRecovery,
    decimal Retention,
    decimal DeductionsTotal,
    decimal Net,
    decimal Vat,
    decimal Payable,
    string Currency,
    int RoundingScale,
    string FormulaVersion,
    string CalcInputsJson)
{
    [JsonIgnore]
    public Money GrossMoney => new(Gross, Currency);

    [JsonIgnore]
    public Money NetMoney => new(Net, Currency);

    [JsonIgnore]
    public Money VatMoney => new(Vat, Currency);

    [JsonIgnore]
    public Money PayableMoney => new(Payable, Currency);
}

/// <summary>
/// Variance between submitted application figures and client-certified figures (Spec 09 §4.18, §6.7, §15.1 G3).
/// </summary>
public sealed record CertificationDifference(
    decimal DifferenceGross,
    decimal DifferenceAdvanceRecovery,
    decimal DifferenceRetention,
    decimal DifferenceDeductions,
    decimal DifferenceNet,
    decimal DifferenceVat,
    decimal DifferencePayable);

