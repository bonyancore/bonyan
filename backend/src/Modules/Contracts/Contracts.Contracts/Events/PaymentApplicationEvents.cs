using Construction.Messaging;

namespace Construction.Contracts.Contracts.Events;

public sealed record WorkPackageAmountV1(
    Guid WorkPackageId,
    decimal Amount);

/// <summary>
/// Published when a payment application is cancelled before certification (Spec 09 §8.1).
/// </summary>
[EventType(EventTypeName)]
public sealed record PaymentApplicationCancelledV1(
    Guid ApplicationId,
    Guid ContractId,
    Guid ProjectId,
    string ApplicationNumber,
    string? Reason) : IIntegrationEvent
{
    public const string EventTypeName = "contracts.payment_application.cancelled.v1";
}

/// <summary>
/// Published when a payment application is submitted to the client (Spec 09 §8.1).
/// </summary>
[EventType(EventTypeName)]
public sealed record PaymentApplicationSubmittedV1(
    Guid ApplicationId,
    Guid ContractId,
    Guid ProjectId,
    string ApplicationNumber,
    int RevisionNo,
    DateOnly PeriodEnd,
    decimal GrossAmount,
    decimal NetAmount,
    decimal PayableAmount,
    DateOnly? ExpectedCertificationDate,
    IReadOnlyList<WorkPackageAmountV1> ByWorkPackage) : IIntegrationEvent
{
    public const string EventTypeName = "contracts.payment_application.submitted.v1";
}

/// <summary>
/// Published when client certification is recorded for a payment application (Spec 09 §8.1).
/// </summary>
[EventType(EventTypeName)]
public sealed record PaymentApplicationCertifiedV1(
    Guid ApplicationId,
    Guid CertificateId,
    Guid ContractId,
    Guid ProjectId,
    decimal CertifiedGross,
    decimal CertifiedRetention,
    decimal CertifiedAdvanceRecovery,
    decimal CertifiedNet,
    decimal CertifiedVat,
    decimal CertifiedPayable,
    DateOnly CertifiedDate,
    DateOnly DueDate,
    string Currency,
    IReadOnlyList<WorkPackageAmountV1> ByWorkPackage) : IIntegrationEvent
{
    public const string EventTypeName = "contracts.payment_application.certified.v1";
}
