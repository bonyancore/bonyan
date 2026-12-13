namespace Construction.GoldenProject.Tests.Seed;

/// <summary>The identifiers the seeder created (or found), keyed for the scenarios that follow.</summary>
public sealed record GoldenTenant(
    Guid TenantId,
    IReadOnlyDictionary<string, Guid> Users,
    Guid ProjectId,
    Guid PlumbingWorkPackageId,
    Guid ConcreteWorkPackageId,
    Guid ClientPartyId,
    Guid SupplierPartyId,
    Guid SubcontractorPartyId,
    Guid CementId,
    Guid PipeId,
    Guid BudgetId);
