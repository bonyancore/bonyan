using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

/// <summary>What a party supplies or works in: exactly one of a trade or a material category.</summary>
public sealed class PartyScope : ITenantScopedEntity
{
    private PartyScope() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid PartyId { get; private set; }
    public Guid? TradeId { get; private set; }
    public Guid? MaterialCategoryId { get; private set; }

    /// <summary>Re-points the scope to the party that survives a merge (or back on undo).</summary>
    public void MoveTo(Guid partyId) => PartyId = partyId;

    public static PartyScope Create(TenantId tenantId, Guid partyId, Guid? tradeId, Guid? materialCategoryId)
    {
        tenantId.EnsureValid();
        if (partyId == Guid.Empty) throw new ArgumentException("PartyId cannot be empty.", nameof(partyId));
        if (tradeId.HasValue == materialCategoryId.HasValue)
            throw new DomainRuleViolation("core.party_scope_invalid");

        return new PartyScope
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            PartyId = partyId,
            TradeId = tradeId,
            MaterialCategoryId = materialCategoryId
        };
    }
}
