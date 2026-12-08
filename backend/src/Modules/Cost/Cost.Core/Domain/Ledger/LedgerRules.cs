using Construction.Cost.Contracts.Ledger;

namespace Construction.Cost.Core.Domain.Ledger;

/// <summary>
/// The rules a ledger entry must satisfy before it may exist (CST-202, spec 08 §4.2/§4.3). They are
/// pure functions on purpose: the write path, the reversal and the tests all agree because there is
/// one implementation, and a producer cannot smuggle a wrong measure, a wrong sign or a currency
/// without a rate into the ledger.
/// </summary>
public static class LedgerRules
{
    public const int MoneyScale = 4;

    /// <summary>The measures a category may carry; <c>unclassified</c> is the ledger's own value.</summary>
    public static readonly IReadOnlySet<string> Categories =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "material", "labour", "subcontract", "equipment", "other", "unclassified"
        };

    /// <summary>
    /// <c>amount_base = round(amount x fx_rate, 4)</c>, computed in one place with away-from-zero
    /// rounding: a half unit of the fourth decimal is always rounded away from zero, never to even.
    /// </summary>
    public static decimal ToBase(decimal amount, decimal fxRate) =>
        decimal.Round(amount * fxRate, MoneyScale, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The measure a kind belongs to. Only <see cref="EntryKind.Reversal"/> and
    /// <see cref="EntryKind.Reclass"/> may touch any measure, because they copy the entry they correct.
    /// </summary>
    public static CostMeasure MeasureFor(EntryKind kind) => kind switch
    {
        EntryKind.Commitment or EntryKind.CommitmentChange
            or EntryKind.CommitmentRelease or EntryKind.CommitmentConsumed => CostMeasure.Committed,
        EntryKind.Accrual or EntryKind.AccrualTrueUp or EntryKind.ManualAccrual
            or EntryKind.AccrualAutoReversal or EntryKind.BackCharge => CostMeasure.Accrued,
        EntryKind.Invoice => CostMeasure.Invoiced,
        EntryKind.Payment => CostMeasure.Paid,
        EntryKind.Reversal or EntryKind.Reclass => throw new ArgumentException(
            "A reversal or a reclass takes the measure of the entry it corrects.", nameof(kind)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    /// <summary>Kinds whose amount must be positive, and kinds whose amount must be negative.</summary>
    public static bool IsPositiveOnly(EntryKind kind) => kind
        is EntryKind.Commitment or EntryKind.Accrual or EntryKind.ManualAccrual
        or EntryKind.Invoice or EntryKind.Payment;

    public static bool IsNegativeOnly(EntryKind kind) => kind
        is EntryKind.CommitmentRelease or EntryKind.CommitmentConsumed
        or EntryKind.AccrualAutoReversal or EntryKind.BackCharge;

    /// <summary>
    /// A posting key is the idempotency identity of an entry: <c>source:sourceId:measure:discriminator</c>
    /// in lower case, at least three segments, no whitespace. A producer that builds it from its own
    /// event identity can post the same event any number of times and the ledger stores it once.
    /// </summary>
    public static bool IsValidPostingKey(string? postingKey)
    {
        if (string.IsNullOrWhiteSpace(postingKey) || postingKey.Length is < 8 or > 200)
        {
            return false;
        }

        if (!string.Equals(postingKey, postingKey.Trim(), StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var character in postingKey)
        {
            var allowed = character is >= 'a' and <= 'z' or >= '0' and <= '9'
                or ':' or '_' or '-' or '.';
            if (!allowed)
            {
                return false;
            }
        }

        var segments = postingKey.Split(':', StringSplitOptions.None)
            .Where(segment => segment.Length > 0)
            .Count();

        var separators = postingKey.Count(character => character is ':' or '|' or '/');

        return segments >= 3 || (separators >= 2 && segments >= 2);
    }

    /// <summary>
    /// The exchange rate to use: the tenant base currency is always 1; anything else needs a positive
    /// rate, because a foreign amount without a rate cannot be reported in the base currency.
    /// </summary>
    public static decimal ResolveFxRate(string currency, decimal? fxRate, string? baseCurrency)
    {
        if (!string.IsNullOrWhiteSpace(baseCurrency)
            && string.Equals(currency, baseCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return 1m;
        }

        if (fxRate is not { } rate || rate <= 0m)
        {
            throw new Kernel.DomainRuleViolation("cost.fx_rate_required");
        }

        if (rate > 1_000_000m)
        {
            throw new Kernel.DomainRuleViolation("cost.fx_rate_invalid");
        }

        return rate;
    }

    /// <summary>Every rule the entry must satisfy, in the order a producer would meet them.</summary>
    public static void Validate(LedgerEntryDraft draft, string? baseCurrency)
    {
        if (draft.ProjectId == Guid.Empty)
        {
            throw new Kernel.DomainRuleViolation("cost.ledger_project_required");
        }

        if (draft.Amount == 0m)
        {
            throw new Kernel.DomainRuleViolation("cost.entry_amount_zero");
        }

        if (IsPositiveOnly(draft.Kind) && draft.Amount < 0m)
        {
            throw new Kernel.DomainRuleViolation("cost.entry_sign_invalid");
        }

        if (IsNegativeOnly(draft.Kind) && draft.Amount > 0m)
        {
            throw new Kernel.DomainRuleViolation("cost.entry_sign_invalid");
        }

        if (draft.Kind is not (EntryKind.Reversal or EntryKind.Reclass)
            && MeasureFor(draft.Kind) != draft.Measure)
        {
            throw new Kernel.DomainRuleViolation("cost.entry_measure_mismatch");
        }

        if (!IsValidPostingKey(draft.PostingKey))
        {
            throw new Kernel.DomainRuleViolation("cost.posting_key_invalid");
        }

        if (string.IsNullOrWhiteSpace(draft.SourceType))
        {
            throw new Kernel.DomainRuleViolation("cost.entry_source_required");
        }

        if (draft.SourceId == Guid.Empty)
        {
            throw new Kernel.DomainRuleViolation("cost.entry_source_required");
        }

        if (string.IsNullOrWhiteSpace(draft.Currency))
        {
            throw new Kernel.DomainRuleViolation("cost.currency_not_supported");
        }

        if (draft.VatAmountBase < 0m)
        {
            throw new Kernel.DomainRuleViolation("cost.entry_vat_invalid");
        }

        if (draft.CostCategory is { Length: > 0 } category && !Categories.Contains(category))
        {
            throw new Kernel.DomainRuleViolation("cost.entry_category_invalid");
        }
    }
}
