using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Periods;

/// <summary>
/// Per-tenant cost settings (spec 08 §5.4). Today it holds the late-posting policy: what happens to a
/// posting whose period already closed. The default is <c>roll_forward</c>, so a late posting lands in
/// the earliest open period instead of being lost.
/// </summary>
public sealed class CostSettings : ITenantScopedEntity, IAuditableEntity
{
    private CostSettings() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public LatePostingPolicy LatePostingPolicy { get; private set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static CostSettings CreateDefault(Guid id, TenantId tenantId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Settings id cannot be empty.", nameof(id));
        }

        tenantId.EnsureValid();

        return new CostSettings
        {
            Id = id,
            TenantId = tenantId,
            LatePostingPolicy = LatePostingPolicy.RollForward
        };
    }

    public void SetLatePostingPolicy(LatePostingPolicy policy) => LatePostingPolicy = policy;
}
