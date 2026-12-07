using System.Text.Json.Serialization;
using Construction.Messaging;

namespace Construction.Core.Contracts.Events;

[EventType("core.party.created.v1")]
public sealed record PartyCreatedV1(
    Guid PartyId, string PartyNo, string? NameAr, string? NameEn,
    string PartyKind, string Status, string[] Roles) : IIntegrationEvent;

[EventType("core.party.updated.v1")]
public sealed record PartyUpdatedV1(
    Guid PartyId, string PartyNo, string Status) : IIntegrationEvent;

[EventType("core.party.blocked.v1")]
public sealed record PartyBlockedV1(
    Guid PartyId, string Scope, string ReasonCode) : IIntegrationEvent;

[EventType("core.party.bank_account_verified.v1")]
public sealed record PartyBankAccountVerifiedV1(
    Guid PartyId, Guid BankAccountId, string Currency, bool IsPrimary) : IIntegrationEvent;

[EventType("core.project.created.v1")]
public sealed record ProjectCreatedV1(
    Guid ProjectId, string Code, string NameAr, string ProjectType,
    string ContractCurrency, Guid? ClientPartyId, string Status, string Origin) : IIntegrationEvent;

[EventType("core.work_package.created.v1")]
public sealed record WorkPackageCreatedV1(
    Guid WorkPackageId, Guid ProjectId, Guid TradeId, Guid? ZoneId,
    string Code, string NameAr, string Status,
    string ProgressMethod, bool IsTimeRelated) : IIntegrationEvent;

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