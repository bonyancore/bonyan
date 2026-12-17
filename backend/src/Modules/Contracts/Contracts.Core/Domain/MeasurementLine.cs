using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Line inside a <see cref="MeasurementSheet"/> (Spec 09 §4.10, BR-CON-03..06).
/// </summary>
public sealed class MeasurementLine
{
    private MeasurementLine() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Guid SheetId { get; private set; }
    public Guid BoqItemId { get; private set; }
    public decimal PreviousQty { get; private set; }
    public decimal CurrentQty { get; private set; }
    public decimal CumulativeQty { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public decimal? SuggestedQty { get; private set; }
    public Guid[]? SourceFactIds { get; private set; }
    public bool IsCorrection { get; private set; }
    public string? CorrectionReason { get; private set; }
    public bool IsVerified { get; private set; }
    public bool OverBoq { get; private set; }
    public string? Notes { get; private set; }
    public uint RowVersion { get; private set; }

    internal static MeasurementLine Create(
        TenantId tenantId,
        Guid sheetId,
        Guid boqItemId,
        string unitCode,
        decimal previousQty,
        decimal currentQty,
        decimal? suggestedQty,
        Guid[]? sourceFactIds,
        decimal boqCurrentQty)
    {
        var prev = Round4(previousQty);
        var curr = Round4(currentQty);
        var cum = Round4(prev + curr);

        return new MeasurementLine
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SheetId = sheetId,
            BoqItemId = boqItemId,
            UnitCode = unitCode.Trim().ToUpperInvariant(),
            PreviousQty = prev,
            CurrentQty = curr,
            CumulativeQty = cum,
            SuggestedQty = suggestedQty.HasValue ? Round4(suggestedQty.Value) : null,
            SourceFactIds = sourceFactIds,
            IsCorrection = false,
            CorrectionReason = null,
            IsVerified = false,
            OverBoq = cum > boqCurrentQty,
            Notes = null,
            RowVersion = 1
        };
    }

    internal Result UpdateQuantity(
        decimal currentQty,
        bool isCorrection,
        string? correctionReason,
        bool canCorrectNegative,
        string? notes,
        decimal boqCurrentQty)
    {
        var curr = Round4(currentQty);
        if (curr < 0m)
        {
            if (!isCorrection || !canCorrectNegative)
            {
                return Result.Failure(Error.Validation(
                    ContractsErrorCodes.NegativeQuantity,
                    ContractsErrorCodes.English(ContractsErrorCodes.NegativeQuantity)));
            }

            if (string.IsNullOrWhiteSpace(correctionReason))
            {
                return Result.Failure(Error.Validation(
                    ContractsErrorCodes.CorrectionReasonRequired,
                    ContractsErrorCodes.English(ContractsErrorCodes.CorrectionReasonRequired)));
            }
        }

        var cum = Round4(PreviousQty + curr);
        if (cum < 0m)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.NegativeQuantity,
                ContractsErrorCodes.English(ContractsErrorCodes.NegativeQuantity)));
        }

        CurrentQty = curr;
        CumulativeQty = cum;
        IsCorrection = curr < 0m && isCorrection;
        CorrectionReason = string.IsNullOrWhiteSpace(correctionReason) ? null : correctionReason.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        OverBoq = cum > boqCurrentQty;
        RowVersion++;
        return Result.Success();
    }

    internal void MarkVerified()
    {
        IsVerified = true;
        RowVersion++;
    }

    internal bool ApplySuggestion(decimal boqCurrentQty)
    {
        if (!SuggestedQty.HasValue)
        {
            return false;
        }

        // Spec 09 §7.3: copy suggestedQty into currentQty for lines not yet edited (RowVersion == 1)
        if (RowVersion > 1)
        {
            return false;
        }

        var suggested = Round4(SuggestedQty.Value);
        CurrentQty = suggested;
        CumulativeQty = Round4(PreviousQty + suggested);
        OverBoq = CumulativeQty > boqCurrentQty;
        RowVersion++;
        return true;
    }

    private static decimal Round4(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
