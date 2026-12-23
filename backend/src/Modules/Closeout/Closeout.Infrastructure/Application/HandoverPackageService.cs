using Construction.Closeout.Contracts;
using Construction.Closeout.Contracts.Dtos;
using Construction.Closeout.Contracts.Events;
using Construction.Closeout.Core.Application;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Closeout.Infrastructure.Persistence;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Construction.Closeout.Infrastructure.Application;

internal sealed class HandoverPackageService(
    CloseoutDbContext db,
    ITenantContext tenantContext,
    IProjectContext projects) : IHandoverPackageService
{
    private static readonly HashSet<string> HandoverTypes = ["preliminary", "final"];

    public async Task<Result<HandoverPackageDto>> CompleteAsync(
        Guid actorId,
        CompleteHandoverRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant || actorId == Guid.Empty || request is null)
        {
            return Result.Failure<HandoverPackageDto>(InputInvalid());
        }

        var handoverType = request.HandoverType?.Trim().ToLowerInvariant();
        if (request.ProjectId == Guid.Empty
            || handoverType is null || !HandoverTypes.Contains(handoverType)
            || request.HandoverCompletedOn == default
            || request.OpenCriticalCount < 0
            || request.OpenCount < 0)
        {
            return Result.Failure<HandoverPackageDto>(InputInvalid());
        }

        var access = await projects.EnsureAccessAsync(
            request.ProjectId, true, CloseoutPermissions.Manage, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return Result.Failure<HandoverPackageDto>(access.Error);
        }

        var id = Guid.CreateVersion7();
        var packageNo = "HO-" + id.ToString("N")[..8].ToUpperInvariant();
        var createdAt = DateTimeOffset.UtcNow;

        new EfOutboxWriter(db, tenantContext).Publish(
            new CloseoutHandoverCompletedEventV1(
                id,
                packageNo,
                request.ProjectId,
                request.ContractId,
                handoverType,
                request.HandoverCompletedOn,
                request.OpenCriticalCount,
                request.OpenCount),
            projectId: request.ProjectId,
            actorId: actorId);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success(new HandoverPackageDto(
            id,
            packageNo,
            request.ProjectId,
            request.ContractId,
            handoverType,
            request.HandoverCompletedOn,
            request.OpenCriticalCount,
            request.OpenCount,
            createdAt));
    }

    private static Error InputInvalid() => Error.Validation(
        CloseoutErrorCodes.HandoverInputInvalid,
        CloseoutErrorCodes.English(CloseoutErrorCodes.HandoverInputInvalid));
}