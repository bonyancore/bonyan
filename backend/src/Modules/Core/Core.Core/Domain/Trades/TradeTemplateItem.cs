using Construction.Core.Core.Domain.WorkPackages;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Trades;

/// <summary>One trade inside a template, and where it creates work packages.</summary>
public sealed class TradeTemplateItem : ITenantScopedEntity, IAuditableEntity
{
    private TradeTemplateItem() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid TemplateId { get; private set; }
    public Guid TradeId { get; private set; }
    public TemplateItemScope Scope { get; private set; }
    public bool IncludeByDefault { get; private set; }
    public ProgressMethod? ProgressMethodOverride { get; private set; }
    public CostCodeMode CostCodeMode { get; private set; }
    public int SortOrder { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static TradeTemplateItem Create(
        Guid id,
        TenantId tenantId,
        Guid templateId,
        Guid tradeId,
        TemplateItemScope scope,
        int sortOrder,
        bool includeByDefault = true,
        ProgressMethod? progressMethodOverride = null,
        CostCodeMode costCodeMode = CostCodeMode.TradeDefaults)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("TemplateItemId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (templateId == Guid.Empty)
            throw new ArgumentException("TemplateId cannot be empty.", nameof(templateId));
        if (tradeId == Guid.Empty)
            throw new ArgumentException("TradeId cannot be empty.", nameof(tradeId));

        return new TradeTemplateItem
        {
            Id = id,
            TenantId = tenantId,
            TemplateId = templateId,
            TradeId = tradeId,
            Scope = scope,
            SortOrder = sortOrder,
            IncludeByDefault = includeByDefault,
            ProgressMethodOverride = progressMethodOverride,
            CostCodeMode = costCodeMode
        };
    }

    /// <summary>Edits where and how the item creates work packages.</summary>
    public void UpdateDetails(
        TemplateItemScope scope,
        int sortOrder,
        bool includeByDefault = true,
        ProgressMethod? progressMethodOverride = null,
        CostCodeMode costCodeMode = CostCodeMode.TradeDefaults)
    {
        Scope = scope;
        SortOrder = sortOrder;
        IncludeByDefault = includeByDefault;
        ProgressMethodOverride = progressMethodOverride;
        CostCodeMode = costCodeMode;
    }

    /// <summary>Seed refresh; the caller skips items of customised templates.</summary>
    public bool ApplySeed(TemplateItemScope scope, bool includeByDefault, int sortOrder)
    {
        if (Scope == scope && IncludeByDefault == includeByDefault && SortOrder == sortOrder)
        {
            return false;
        }

        (Scope, IncludeByDefault, SortOrder) = (scope, includeByDefault, sortOrder);
        return true;
    }
}
