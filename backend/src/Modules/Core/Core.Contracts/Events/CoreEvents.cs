using System.Text.Json.Serialization;
using Construction.Messaging;

namespace Construction.Core.Contracts.Events;

[EventType("core.party.created.v1")]
public sealed record PartyCreatedV1(
    Guid PartyId, string PartyNo, string? NameAr, string? NameEn,
    string PartyKind, string Status, string[] Roles) : IIntegrationEvent;

[EventType("core.party.updated.v1")]
public sealed record PartyUpdatedV1(
    Guid PartyId, string PartyNo, string Status,
    string[]? ChangedFields = null, string[]? Roles = null,
    string[]? QualificationStatuses = null) : IIntegrationEvent;

[EventType("core.party.blocked.v1")]
public sealed record PartyBlockedV1(
    Guid PartyId, string Scope, string ReasonCode,
    DateTimeOffset? BlockedAt = null) : IIntegrationEvent;

[EventType("core.party.unblocked.v1")]
public sealed record PartyUnblockedV1(Guid PartyId, DateTimeOffset UnblockedAt) : IIntegrationEvent;

[EventType("core.party.merged.v1")]
public sealed record PartyMergedV1(Guid FromPartyId, Guid ToPartyId, Guid MergeLogId) : IIntegrationEvent;

[EventType("core.party.bank_account_verified.v1")]
public sealed record PartyBankAccountVerifiedV1(
    Guid PartyId, Guid BankAccountId, string Currency, bool IsPrimary) : IIntegrationEvent;

[EventType("core.cost_code.created.v1")]
public sealed record CostCodeCreatedV1(
    Guid CostCodeId, string Code, string NameAr, string? Category,
    Guid? TradeId, Guid? ParentId, bool IsPostable, string Path) : IIntegrationEvent;

[EventType("core.cost_code.updated.v1")]
public sealed record CostCodeUpdatedV1(
    Guid CostCodeId, string[] ChangedFields, bool IsActive, bool IsPostable, string Path) : IIntegrationEvent;

[EventType("core.project.created.v1")]
public sealed record ProjectCreatedV1(
    Guid ProjectId, string Code, string NameAr, string ProjectType,
    string ContractCurrency, Guid? ClientPartyId, string Status, string Origin) : IIntegrationEvent;

[EventType("core.work_package.created.v1")]
public sealed record WorkPackageCreatedV1(
    Guid WorkPackageId, Guid ProjectId, Guid TradeId, Guid? ZoneId,
    string Code, string NameAr, string Status,
    string ProgressMethod, bool IsTimeRelated,
    Guid[]? CostCodeIds = null,
    Guid? DefaultCostCodeId = null) : IIntegrationEvent;

[EventType("core.project.activated.v1")]
public sealed record ProjectActivatedV1(
    Guid ProjectId, DateOnly ActualStartDate,
    bool GoLiveOverridden, string[] OverriddenCheckKeys,
    Guid? TradeTemplateId) : IIntegrationEvent;

[EventType("core.project.closed.v1")]
public sealed record ProjectClosedV1(
    Guid ProjectId, DateOnly ActualEndDate,
    DateTimeOffset ClosedAt, bool Overridden) : IIntegrationEvent;

[EventType("core.project.status_changed.v1")]
public sealed record ProjectStatusChangedV1(
    Guid ProjectId, string From, string To,
    string? Reason, DateTimeOffset ChangedAt) : IIntegrationEvent;

[EventType("core.work_package.updated.v1")]
public sealed record WorkPackageUpdatedV1(
    Guid WorkPackageId, Guid ProjectId,
    string[] ChangedFields, string Status, string? PreviousStatus,
    Guid[]? CostCodeIds = null, string? NameAr = null) : IIntegrationEvent;

[EventType("core.work_package.archived.v1")]
public sealed record WorkPackageArchivedV1(
    Guid WorkPackageId, Guid ProjectId, string Code) : IIntegrationEvent;

[EventType("core.material.created.v1")]
public sealed record MaterialCreatedV1(
    Guid MaterialId, string Code, string NameAr, Guid CategoryId,
    string BaseUnitCode, string Status, int ValidityDays) : IIntegrationEvent
{
    [JsonIgnore]
    public Guid AggregateId => MaterialId;
}

[EventType("core.material.updated.v1")]
public sealed record MaterialUpdatedV1(
    Guid MaterialId, string[] ChangedFields, string Status, int ValidityDays) : IIntegrationEvent
{
    [JsonIgnore]
    public Guid AggregateId => MaterialId;
}

[EventType("core.material.merged.v1")]
public sealed record MaterialMergedV1(
    Guid FromMaterialId, Guid ToMaterialId, Guid MergeLogId) : IIntegrationEvent
{
    [JsonIgnore]
    public Guid AggregateId => FromMaterialId;
}

[EventType("core.fiscal_year.created.v1")]
public sealed record FiscalYearCreatedV1(
    Guid FiscalYearId, int YearLabel, DateOnly StartDate, DateOnly EndDate) : IIntegrationEvent
{
    [JsonIgnore]
    public Guid AggregateId => FiscalYearId;
}
