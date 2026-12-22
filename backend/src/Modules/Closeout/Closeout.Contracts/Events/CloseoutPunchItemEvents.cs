using Construction.Messaging;

namespace Construction.Closeout.Contracts.Events;

[EventType(EventTypeName)]
public sealed record CloseoutPunchItemRaisedV1(
    Guid PunchItemId,
    string PunchNo,
    Guid ProjectId,
    Guid WorkPackageId,
    string Severity,
    bool IsCritical,
    string Phase,
    int OpenCount,
    int OpenCriticalCount) : IIntegrationEvent
{
    public const string EventTypeName = "closeout.punch_item.raised.v1";
}

[EventType(EventTypeName)]
public sealed record CloseoutPunchItemClosedV1(
    Guid PunchItemId,
    string PunchNo,
    Guid ProjectId,
    Guid WorkPackageId,
    string Severity,
    bool IsCritical,
    string Phase,
    string ClosureKind,
    int OpenCount,
    int OpenCriticalCount) : IIntegrationEvent
{
    public const string EventTypeName = "closeout.punch_item.closed.v1";
}
