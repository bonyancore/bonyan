namespace Construction.Cost.Contracts.Periods;

/// <summary>
/// A calendar month, as the wire and the contracts see it. The domain's richer
/// <c>Construction.Cost.Core.Domain.Periods.PeriodKey</c> converts to and from this type at the module
/// boundary, so <c>Cost.Contracts</c> never depends on <c>Cost.Core</c>.
/// </summary>
public readonly record struct CostPeriodKey(int Year, int Month)
{
    public override string ToString() => $"{Year:D4}-{Month:D2}";
}

/// <summary>
/// What a tenant does with a posting that arrives after its period closed (spec 08 §5.4).
/// Mirrors the domain enum at the module boundary.
/// </summary>
public enum CostLatePostingPolicy
{
    RollForward,
    Suspend
}

/// <summary>
/// The synchronous gate every cost posting goes through (CST-205, spec 08 §5.4). The ledger writer
/// calls it inside its own transaction, so a posting can never land in a closed period by going
/// around the API. Implemented in <c>Cost.Infrastructure</c>; consumed by CST-202.
/// </summary>
public interface ICostPeriodGuard
{
    /// <summary>
    /// True when <paramref name="postingDate"/> falls in a period of <paramref name="projectId"/> that
    /// accepts postings. A month with no period row yet counts as open: periods are created lazily, so
    /// the absence of a row must not block a legitimate posting.
    /// </summary>
    Task<bool> IsOpenAsync(
        Guid projectId,
        DateOnly postingDate,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves the period a posting dated <paramref name="postingDate"/> must actually land in,
    /// applying the tenant's late-posting policy when the natural period is closed.
    /// </summary>
    Task<PostingPeriodResolution> ResolvePostingPeriodAsync(
        Guid projectId,
        DateOnly postingDate,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Where a posting lands, and whether it had to move. <see cref="IsLatePosting"/> is true when the
/// natural period was closed and the tenant's policy moved the posting forward.
/// </summary>
public sealed record PostingPeriodResolution(
    Guid? PeriodId,
    CostPeriodKey Period,
    bool IsLatePosting,
    bool IsSuspended,
    CostLatePostingPolicy Policy);
