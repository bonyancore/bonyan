namespace Construction.Cost.Contracts.Ledger;

/// <summary>
/// The four cost states of spec 08 §1.2. They are **never summed together** (BR-X-02): a committed
/// amount is a promise, an accrued amount is recognised cost, an invoiced amount is a document and a
/// paid amount is cash. Every reader returns them side by side, never as one total.
/// </summary>
public enum CostMeasure
{
    Committed,
    Accrued,
    Invoiced,
    Paid
}

public static class CostMeasureNames
{
    public static string ToWireName(this CostMeasure measure) => measure switch
    {
        CostMeasure.Committed => "committed",
        CostMeasure.Accrued => "accrued",
        CostMeasure.Invoiced => "invoiced",
        CostMeasure.Paid => "paid",
        _ => throw new ArgumentOutOfRangeException(nameof(measure), measure, null)
    };

    public static bool TryParse(string? value, out CostMeasure measure)
    {
        switch (value)
        {
            case "committed":
                measure = CostMeasure.Committed;
                return true;
            case "accrued":
                measure = CostMeasure.Accrued;
                return true;
            case "invoiced":
                measure = CostMeasure.Invoiced;
                return true;
            case "paid":
                measure = CostMeasure.Paid;
                return true;
            default:
                measure = default;
                return false;
        }
    }

    public static CostMeasure Parse(string value) =>
        TryParse(value, out var measure)
            ? measure
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown cost measure.");
}
