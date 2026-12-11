namespace Construction.Cost.Core.Application.Ledger;

/// <summary>
/// The tenant's base currency, which is what <c>amount_base</c> is expressed in (spec 08 §4). Cost reads
/// it from the platform tenant record; this port keeps that read behind one member so the ledger rules
/// stay pure and testable. Round 3 replaces it with the Platform contract once Core owns project currency.
/// </summary>
public interface ITenantBaseCurrency
{
    Task<string?> GetAsync(CancellationToken cancellationToken = default);
}
