using Construction.Messaging;

namespace Construction.Core.Contracts.Events;

[EventType("core.project.created.v1")]
public sealed record ProjectCreatedV1(
    Guid ProjectId, string Code, string NameAr, string ProjectType,
    string ContractCurrency, Guid? ClientPartyId, string Status, string Origin) : IIntegrationEvent;

[EventType("core.work_package.created.v1")]
public sealed record WorkPackageCreatedV1(
    Guid WorkPackageId, Guid ProjectId, Guid TradeId, Guid? ZoneId,
    string Code, string NameAr, string Status,
    string ProgressMethod, bool IsTimeRelated) : IIntegrationEvent;