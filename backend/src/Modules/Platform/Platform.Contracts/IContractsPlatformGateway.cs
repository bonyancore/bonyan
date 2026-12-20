using System.Data.Common;
using Construction.Kernel;

namespace Construction.Platform.Contracts;

public static class ContractsApprovalRecordTypes
{
    public const string PaymentApplication = "contracts.payment_application";
    public const string RetentionRelease = "contracts.retention_release";
}

public static class ContractsNumberSeriesCodes
{
    public const string Contract = "CT";
    public const string MeasurementSheet = "MS";
    public const string PaymentApplication = "PA";
    public const string Certificate = "CRT";
    public const string RetentionRelease = "RRL";
    public const string Guarantee = "GL";
}

/// <summary>
/// Enlists Platform numbering and approval writes in Contracts' open, tenant-scoped transaction.
/// </summary>
public interface IContractsPlatformGateway
{
    Task<string> AllocateDocumentNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        string seriesCode,
        string recordType,
        Guid recordId,
        Guid projectId,
        CancellationToken cancellationToken = default);

    Task<Result<Guid>> RequestApprovalAsync(
        DbConnection connection,
        DbTransaction transaction,
        string recordType,
        Guid actorId,
        Guid recordId,
        Guid projectId,
        decimal amount,
        string currency,
        string? recordNumber = null,
        CancellationToken cancellationToken = default);

    Task<ApprovalInstanceDto?> GetApprovalAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    Task<Result<ApprovalInstanceDto>> DecideApprovalAsync(
        Guid instanceId,
        bool approve,
        string? comment,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default);
}

public sealed record ContractsNotificationRequest(
    Guid TenantId,
    string TemplateCode,
    string Discriminator,
    string PermissionCode,
    IReadOnlyDictionary<string, object?> Parameters,
    string Link,
    string EntityType,
    Guid EntityId,
    Guid? ProjectId,
    string Priority = "normal",
    string? DedupeKey = null);

public interface IContractsNotificationGateway
{
    Task EnqueueByPermissionAsync(
        ContractsNotificationRequest request,
        CancellationToken cancellationToken = default);
}
