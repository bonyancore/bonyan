namespace Construction.Procurement.Core.Domain.SupplierInvoices;

public enum InvoiceMatchLineResult
{
    Matched,
    WithinTolerance,
    QtyOverReceived,
    QtyOverOrdered,
    NoReceipt,
    ReceiptNotAccepted,
    PriceVariance,
    UnorderedItem
}

public sealed record ThreeWayMatchInput(
    bool HasPurchaseOrderLine,
    bool ReceiptRequired,
    decimal OrderedQty,
    decimal DeliveredQtyToDate,
    decimal AcceptedQtyToDate,
    decimal InvoicedQtyBefore,
    decimal InvoiceQty,
    decimal PurchaseOrderUnitPrice,
    decimal InvoiceUnitPrice,
    decimal InvoiceQtyTolerancePct,
    decimal InvoicePriceTolerancePct,
    decimal InvoiceAmountTolerance,
    decimal OverDeliveryTolerancePct);

public sealed record ThreeWayMatchResult(
    InvoiceMatchLineResult Result,
    decimal MatchableQty,
    decimal QtyVariance,
    decimal? PriceVariancePct,
    decimal AmountVariance,
    decimal AccruedAmountMatched);

/// <summary>Pure implementation of PRC-410 BR-PRC-45.</summary>
public static class ThreeWayMatcher
{
    public static ThreeWayMatchResult Match(ThreeWayMatchInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!input.HasPurchaseOrderLine)
            return Result(InvoiceMatchLineResult.UnorderedItem, 0m, input, 0m, null, 0m);
        if (input.OrderedQty < 0 || input.DeliveredQtyToDate < 0 || input.AcceptedQtyToDate < 0 ||
            input.AcceptedQtyToDate > input.DeliveredQtyToDate || input.InvoicedQtyBefore < 0 || input.InvoiceQty < 0 || input.InvoiceQtyTolerancePct < 0 ||
            input.InvoicePriceTolerancePct < 0 || input.InvoiceAmountTolerance < 0 ||
            input.OverDeliveryTolerancePct < 0 || input.PurchaseOrderUnitPrice < 0 || input.InvoiceUnitPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(input), "Match quantities, prices and tolerances cannot be negative.");

        if (input.ReceiptRequired && input.DeliveredQtyToDate == 0)
            return Result(InvoiceMatchLineResult.NoReceipt, 0m, input, 0m, null, 0m);
        if (input.ReceiptRequired && input.DeliveredQtyToDate > 0 && input.AcceptedQtyToDate == 0)
            return Result(InvoiceMatchLineResult.ReceiptNotAccepted, 0m, input, 0m, null, 0m);

        var matchable = Math.Max(0m,
            (input.ReceiptRequired ? input.AcceptedQtyToDate : input.OrderedQty) - input.InvoicedQtyBefore);
        var quantityResult = input.InvoiceQty <= matchable
            ? InvoiceMatchLineResult.Matched
            : input.InvoiceQty <= matchable * (1m + input.InvoiceQtyTolerancePct / 100m)
                ? InvoiceMatchLineResult.WithinTolerance
                : input.InvoicedQtyBefore + input.InvoiceQty <= input.OrderedQty * (1m + input.OverDeliveryTolerancePct / 100m)
                    ? InvoiceMatchLineResult.QtyOverReceived
                    : InvoiceMatchLineResult.QtyOverOrdered;

        var amountVariance = Round((input.InvoiceUnitPrice - input.PurchaseOrderUnitPrice) * input.InvoiceQty);
        decimal? priceVariancePct = input.PurchaseOrderUnitPrice == 0m
            ? input.InvoiceUnitPrice == 0m ? 0m : null
            : Round((input.InvoiceUnitPrice - input.PurchaseOrderUnitPrice) / input.PurchaseOrderUnitPrice * 100m);
        // A supplier price below the PO price is always acceptable per BR-PRC-45. For an
        // increase, either the percentage or the absolute amount threshold may allow it.
        var priceWithinTolerance = input.InvoiceUnitPrice <= input.PurchaseOrderUnitPrice ||
            (priceVariancePct.HasValue && Math.Abs(priceVariancePct.Value) <= input.InvoicePriceTolerancePct) ||
            Math.Abs(amountVariance) <= input.InvoiceAmountTolerance;
        var pricePasses = priceWithinTolerance;
        var lineResult = !pricePasses
            ? InvoiceMatchLineResult.PriceVariance
            : quantityResult == InvoiceMatchLineResult.Matched && input.InvoiceUnitPrice != input.PurchaseOrderUnitPrice
                ? InvoiceMatchLineResult.WithinTolerance
                : quantityResult;
        var accrued = Round(Math.Min(Math.Max(input.InvoiceQty, 0m), matchable) * input.PurchaseOrderUnitPrice);
        return Result(lineResult, matchable, input, amountVariance, priceVariancePct, accrued, quantityResult);
    }

    private static ThreeWayMatchResult Result(InvoiceMatchLineResult result, decimal matchable,
        ThreeWayMatchInput input, decimal amountVariance, decimal? priceVariancePct, decimal accrued,
        InvoiceMatchLineResult? quantityResult = null) => new(
        result == InvoiceMatchLineResult.Matched && quantityResult == InvoiceMatchLineResult.WithinTolerance
            ? InvoiceMatchLineResult.WithinTolerance
            : result,
        matchable,
        Round(input.InvoiceQty - matchable),
        priceVariancePct,
        amountVariance,
        accrued);

    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
