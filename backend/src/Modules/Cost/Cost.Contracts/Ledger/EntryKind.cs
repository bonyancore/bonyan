namespace Construction.Cost.Contracts.Ledger;

/// <summary>
/// The ledger's entry kinds (spec 08 §4.2 <c>entry_kind</c>). A kind decides which measure it moves
/// and which sign it may carry, so one source event can never be posted as the wrong state.
/// </summary>
public enum EntryKind
{
    Commitment,
    CommitmentChange,
    CommitmentRelease,
    CommitmentConsumed,
    Accrual,
    AccrualTrueUp,
    ManualAccrual,
    AccrualAutoReversal,
    Invoice,
    Payment,
    BackCharge,
    Reversal,
    Reclass
}

public static class EntryKindNames
{
    public static string ToWireName(this EntryKind kind) => kind switch
    {
        EntryKind.Commitment => "commitment",
        EntryKind.CommitmentChange => "commitment_change",
        EntryKind.CommitmentRelease => "commitment_release",
        EntryKind.CommitmentConsumed => "commitment_consumed",
        EntryKind.Accrual => "accrual",
        EntryKind.AccrualTrueUp => "accrual_trueup",
        EntryKind.ManualAccrual => "manual_accrual",
        EntryKind.AccrualAutoReversal => "accrual_auto_reversal",
        EntryKind.Invoice => "invoice",
        EntryKind.Payment => "payment",
        EntryKind.BackCharge => "backcharge",
        EntryKind.Reversal => "reversal",
        EntryKind.Reclass => "reclass",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    public static bool TryParse(string? value, out EntryKind kind)
    {
        foreach (var candidate in Enum.GetValues<EntryKind>())
        {
            if (candidate.ToWireName() == value)
            {
                kind = candidate;
                return true;
            }
        }

        kind = default;
        return false;
    }

    public static EntryKind Parse(string value) =>
        TryParse(value, out var kind)
            ? kind
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown entry kind.");
}
