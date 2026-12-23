using Construction.Messaging;

namespace Construction.Closeout.Contracts.Events;

[EventType(EventTypeName)]
public sealed record CloseoutHandoverCompletedEventV1(
    Guid HandoverPackageId,
    string PackageNo,
    Guid ProjectId,
    Guid? ContractId,
    string HandoverType,
    DateOnly HandoverCompletedOn,
    int OpenCriticalCount,
    int OpenCount) : IIntegrationEvent
{
    public const string EventTypeName = "closeout.handover.completed.v1";
}