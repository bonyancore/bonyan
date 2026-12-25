using Construction.Closeout.Contracts;
using Construction.Closeout.Contracts.Dtos;
using Construction.Closeout.Contracts.Events;
using Construction.Closeout.Core.Application;
using Construction.Closeout.Core.Domain;
using Construction.Closeout.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Construction.Closeout.Infrastructure.Application;

internal sealed class PunchItemService(
    CloseoutDbContext db,
    ITenantContext tenantContext,
    IProjectContext projects) : IPunchItemService
{
    private static readonly HashSet<string> Severities = ["low", "medium", "high"];
    private static readonly HashSet<string> Phases = ["pre_handover", "dlp", "final_inspection"];

    public async Task<Result<IReadOnlyList<PunchItemDto>>> ListAsync(
        Guid projectId,
        string? status = null,
        string? phase = null,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant || projectId == Guid.Empty)
        {
            return Result.Failure<IReadOnlyList<PunchItemDto>>(InputInvalid());
        }

        var access = await projects.EnsureAccessAsync(
            projectId, false, CloseoutPermissions.View, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return Result.Failure<IReadOnlyList<PunchItemDto>>(access.Error);
        }

        var query = db.PunchItems.AsNoTracking().Where(x => x.ProjectId == projectId);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = status.Trim().ToLowerInvariant();
            query = query.Where(x => x.Status == normalizedStatus);
        }

        if (!string.IsNullOrWhiteSpace(phase))
        {
            var normalizedPhase = phase.Trim().ToLowerInvariant();
            query = query.Where(x => x.Phase == normalizedPhase);
        }

        var rows = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<PunchItemDto>>(rows.Select(ToDto).ToArray());
    }

    public async Task<Result<PunchItemDto>> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var punch = await db.PunchItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken).ConfigureAwait(false);
        if (punch is null)
        {
            return Result.Failure<PunchItemDto>(Error.NotFound(
                CloseoutErrorCodes.PunchItemNotFound,
                CloseoutErrorCodes.English(CloseoutErrorCodes.PunchItemNotFound)));
        }

        var access = await projects.EnsureAccessAsync(
            punch.ProjectId, false, CloseoutPermissions.View, cancellationToken).ConfigureAwait(false);
        return access.IsFailure ? Result.Failure<PunchItemDto>(access.Error) : Result.Success(ToDto(punch));
    }

    public async Task<Result<PunchItemDto>> RaiseAsync(
        Guid actorId,
        RaisePunchItemRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant || actorId == Guid.Empty || request is null)
        {
            return Result.Failure<PunchItemDto>(InputInvalid());
        }

        var title = request.Title?.Trim();
        var severity = request.Severity?.Trim().ToLowerInvariant();
        var phase = request.Phase?.Trim().ToLowerInvariant();
        if (request.ProjectId == Guid.Empty || string.IsNullOrWhiteSpace(title) || title.Length > 300
            || severity is null || !Severities.Contains(severity)
            || phase is null || !Phases.Contains(phase))
        {
            return Result.Failure<PunchItemDto>(InputInvalid());
        }

        var access = await projects.EnsureAccessAsync(
            request.ProjectId, true, CloseoutPermissions.Manage, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return Result.Failure<PunchItemDto>(access.Error);
        }

        var id = Guid.CreateVersion7();
        var punchNo = "SNG-" + id.ToString("N")[..8].ToUpperInvariant();
        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        var punch = PunchItem.Raise(
            id, tenantContext.Current, punchNo, request.ProjectId, request.WorkPackageId,
            title, description, severity, request.IsCritical, phase, actorId);

        var openCount = await db.PunchItems.CountAsync(
            x => x.ProjectId == request.ProjectId && x.Phase == phase && x.Status == "open",
            cancellationToken).ConfigureAwait(false) + 1;
        var openCriticalCount = await db.PunchItems.CountAsync(
            x => x.ProjectId == request.ProjectId && x.Phase == phase && x.Status == "open" && x.IsCritical,
            cancellationToken).ConfigureAwait(false) + (request.IsCritical ? 1 : 0);

        db.PunchItems.Add(punch);
        new EfOutboxWriter(db, tenantContext).Publish(
            new CloseoutPunchItemRaisedV1(
                punch.Id, punch.PunchNo, punch.ProjectId, punch.WorkPackageId ?? Guid.Empty,
                punch.Severity, punch.IsCritical, punch.Phase, openCount, openCriticalCount),
            projectId: punch.ProjectId,
            actorId: actorId);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(ToDto(punch));
    }

    public async Task<Result<PunchItemDto>> CloseAsync(
        Guid actorId,
        Guid id,
        ClosePunchItemRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant || actorId == Guid.Empty)
        {
            return Result.Failure<PunchItemDto>(InputInvalid());
        }

        var punch = await db.PunchItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken).ConfigureAwait(false);
        if (punch is null)
        {
            return Result.Failure<PunchItemDto>(Error.NotFound(
                CloseoutErrorCodes.PunchItemNotFound,
                CloseoutErrorCodes.English(CloseoutErrorCodes.PunchItemNotFound)));
        }

        var access = await projects.EnsureAccessAsync(
            punch.ProjectId, true, CloseoutPermissions.Manage, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return Result.Failure<PunchItemDto>(access.Error);
        }

        if (punch.Status == "closed")
        {
            return Result.Failure<PunchItemDto>(Error.Conflict(
                CloseoutErrorCodes.PunchItemAlreadyClosed,
                CloseoutErrorCodes.English(CloseoutErrorCodes.PunchItemAlreadyClosed)));
        }

        var closureKind = string.IsNullOrWhiteSpace(request?.ClosureKind)
            ? "verified"
            : request.ClosureKind.Trim().ToLowerInvariant();
        if (closureKind.Length > 32)
        {
            return Result.Failure<PunchItemDto>(InputInvalid());
        }

        punch.Close(closureKind, actorId);
        var openCount = await db.PunchItems.CountAsync(
            x => x.Id != id && x.ProjectId == punch.ProjectId && x.Phase == punch.Phase && x.Status == "open",
            cancellationToken).ConfigureAwait(false);
        var openCriticalCount = await db.PunchItems.CountAsync(
            x => x.Id != id && x.ProjectId == punch.ProjectId && x.Phase == punch.Phase && x.Status == "open" && x.IsCritical,
            cancellationToken).ConfigureAwait(false);

        new EfOutboxWriter(db, tenantContext).Publish(
            new CloseoutPunchItemClosedV1(
                punch.Id, punch.PunchNo, punch.ProjectId, punch.WorkPackageId ?? Guid.Empty,
                punch.Severity, punch.IsCritical, punch.Phase, closureKind, openCount, openCriticalCount),
            projectId: punch.ProjectId,
            actorId: actorId);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(ToDto(punch));
    }

    private static PunchItemDto ToDto(PunchItem punch) => new(
        punch.Id, punch.PunchNo, punch.ProjectId, punch.WorkPackageId, punch.Title, punch.Description,
        punch.Severity, punch.IsCritical, punch.Phase, punch.Status, punch.ClosureKind,
        punch.ClosedAt, punch.ClosedBy, new DateTimeOffset(punch.CreatedAt, TimeSpan.Zero), punch.RowVersion);

    private static Error InputInvalid() => Error.Validation(
        CloseoutErrorCodes.PunchItemInputInvalid,
        CloseoutErrorCodes.English(CloseoutErrorCodes.PunchItemInputInvalid));
}
