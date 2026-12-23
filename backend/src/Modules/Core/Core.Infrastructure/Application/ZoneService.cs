using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

internal sealed class ZoneService(
    CoreDbContext db,
    IClock clock,
    ITenantContext tenantContext,
    ReferenceUsageChecker? usageChecker = null) : IZoneService
{
    private readonly ReferenceUsageChecker _usage = usageChecker ?? ReferenceUsageChecker.None;

    /// <summary>
    /// BR-COR-18: creates &lt;building&gt;-B1..Bn below ground, F0 (ground) .. Fm above it and an
    /// optional roof, all or nothing.
    /// </summary>
    public async Task<Result<IReadOnlyList<ZoneSummary>>> GenerateFloorsAsync(
        Guid actorId,
        Guid projectId,
        GenerateFloorsRequest request,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (request.Basements is < 0 or > 10 || request.Floors is < 0 or > 200)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Validation(
                CoreErrorCodes.ZoneFloorRangeInvalid, "Basements must be 0-10 and floors 0-200."));
        }

        var building = await db.Zones
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == request.BuildingZoneId && x.ProjectId == projectId, ct)
            .ConfigureAwait(false);
        if (building is null)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.NotFound(
                CoreErrorCodes.ZoneNotFound, "Building zone not found in this project."));
        }

        if (building.ZoneType != ZoneType.Building || building.Status == ZoneStatus.Archived)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Validation(
                CoreErrorCodes.ZoneParentInvalid, "Floors can only be generated under an active building zone."));
        }

        if (building.Depth >= 5)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Validation(
                CoreErrorCodes.ZoneDepthExceeded, "Zone hierarchy depth cannot exceed 5."));
        }

        var levels = new List<(string Suffix, int Level, string NameAr)>();
        for (var b = request.Basements; b >= 1; b--)
        {
            levels.Add(($"B{b}", -b, $"البدروم {b}"));
        }

        levels.Add(("F0", 0, "الدور الأرضي"));
        for (var f = 1; f <= request.Floors; f++)
        {
            levels.Add(($"F{f}", f, $"الدور {f}"));
        }

        if (request.Roof)
        {
            levels.Add(("RF", request.Floors + 1, "السطح"));
        }

        var codes = levels.Select(l => $"{building.Code}-{l.Suffix}").ToList();
        var taken = await db.Zones
            .Where(x => x.ProjectId == projectId && codes.Contains(x.Code))
            .Select(x => x.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        if (taken.Count > 0)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Conflict(
                CoreErrorCodes.ZoneCodeDuplicate, $"Zone codes already exist: {string.Join(", ", taken)}."));
        }

        var now = clock.UtcNow.UtcDateTime;
        var created = new List<ProjectZone>(levels.Count);
        try
        {
            for (var index = 0; index < levels.Count; index++)
            {
                var level = levels[index];
                var code = codes[index];
                var nameAr = string.IsNullOrWhiteSpace(request.NamePattern)
                    ? level.NameAr
                    : request.NamePattern.Replace("{n}", level.Suffix, StringComparison.Ordinal);

                var zone = ProjectZone.Create(
                    id: Guid.CreateVersion7(),
                    tenantId: tenantContext.Current,
                    projectId: projectId,
                    code: code,
                    nameAr: nameAr,
                    zoneType: ZoneType.Floor,
                    path: $"{building.Path}/{code}",
                    depth: building.Depth + 1,
                    sortOrder: index,
                    parentId: building.Id,
                    levelNo: level.Level);
                zone.CreatedAt = now;
                zone.CreatedBy = actorId;
                zone.UpdatedAt = now;
                zone.UpdatedBy = actorId;
                created.Add(zone);
            }

            db.Zones.AddRange(created);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Conflict(
                CoreErrorCodes.ZoneCodeDuplicate, "One of the floor codes already exists in this project."));
        }

        return Result.Success<IReadOnlyList<ZoneSummary>>(created.Select(ToSummary).ToList());
    }

    public async Task<Result<ZoneSummary>> CreateAsync(
        Guid actorId,
        CreateZoneRequest request,
        CancellationToken ct = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                "core.actor_id_invalid", "Actor ID cannot be empty."));
        }

        if (request.ProjectId == Guid.Empty)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                "core.project_id_invalid", "Project ID cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                CoreErrorCodes.ZoneCodeRequired, "Zone code is required."));
        }

        if (string.IsNullOrWhiteSpace(request.NameAr) && string.IsNullOrWhiteSpace(request.NameEn))
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                CoreErrorCodes.ZoneNameRequired, "Zone name in Arabic or English is required."));
        }

        ZoneType zoneType;
        try
        {
            zoneType = ZoneEnumExtensions.ParseZoneType(request.ZoneType);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                CoreErrorCodes.ZoneTypeInvalid, $"Unknown zone type '{request.ZoneType}'."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ZoneSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var projectExists = await db.Projects
            .AnyAsync(p => p.Id == request.ProjectId, ct)
            .ConfigureAwait(false);
        if (!projectExists)
        {
            return Result.Failure<ZoneSummary>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        var normalizedCode = request.Code.Trim();
        var duplicateExists = await db.Zones
            .AnyAsync(z => z.ProjectId == request.ProjectId && z.Code == normalizedCode, ct)
            .ConfigureAwait(false);
        if (duplicateExists)
        {
            return Result.Failure<ZoneSummary>(Error.Conflict(
                CoreErrorCodes.ZoneCodeDuplicate, $"Zone code '{normalizedCode}' already exists in this project."));
        }

        string path;
        int depth;
        if (request.ParentId.HasValue)
        {
            var parent = await db.Zones
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    z => z.Id == request.ParentId.Value && z.ProjectId == request.ProjectId,
                    ct)
                .ConfigureAwait(false);
            if (parent is null)
            {
                return Result.Failure<ZoneSummary>(Error.NotFound(
                    CoreErrorCodes.ZoneNotFound, "Parent zone not found in this project."));
            }

            if (parent.Status == ZoneStatus.Archived)
            {
                return Result.Failure<ZoneSummary>(Error.Validation(
                    CoreErrorCodes.ZoneParentInvalid, "Cannot create a child zone under an archived parent zone."));
            }

            depth = parent.Depth + 1;
            if (depth > 5)
            {
                return Result.Failure<ZoneSummary>(Error.Validation(
                    CoreErrorCodes.ZoneDepthExceeded, "Zone hierarchy depth cannot exceed 5."));
            }

            path = $"{parent.Path}/{normalizedCode}";
        }
        else
        {
            depth = 1;
            path = $"/{normalizedCode}";
        }

        var tenantId = tenantContext.Current;
        var zoneId = Guid.CreateVersion7();

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        try
        {
            var zone = ProjectZone.Create(
                id: zoneId,
                tenantId: tenantId,
                projectId: request.ProjectId,
                code: normalizedCode,
                nameAr: request.NameAr ?? request.NameEn!,
                zoneType: zoneType,
                path: path,
                depth: depth,
                sortOrder: request.SortOrder,
                parentId: request.ParentId,
                nameEn: request.NameEn,
                levelNo: request.LevelNo,
                grossAreaM2: request.GrossAreaM2);

            var now = clock.UtcNow.UtcDateTime;
            zone.CreatedAt = now;
            zone.CreatedBy = actorId;
            zone.UpdatedAt = now;
            zone.UpdatedBy = actorId;

            db.Zones.Add(zone);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(zone));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.Conflict(
                CoreErrorCodes.ZoneCodeDuplicate, $"Zone code '{normalizedCode}' already exists in this project."));
        }
    }

    public async Task<Result<IReadOnlyList<ZoneSummary>>> GetTreeAsync(
        Guid projectId,
        CancellationToken ct = default)
    {
        if (projectId == Guid.Empty)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Validation(
                "core.project_id_invalid", "Project ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var projectExists = await db.Projects
            .AnyAsync(p => p.Id == projectId, ct)
            .ConfigureAwait(false);
        if (!projectExists)
        {
            return Result.Failure<IReadOnlyList<ZoneSummary>>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        var zones = await db.Zones
            .AsNoTracking()
            .Where(z => z.ProjectId == projectId)
            .OrderBy(z => z.Depth)
            .ThenBy(z => z.SortOrder)
            .ThenBy(z => z.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<ZoneSummary>>(zones.Select(ToSummary).ToArray());
    }

    public async Task<Result<ZoneSummary>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                "core.zone_id_invalid", "Zone ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ZoneSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var zone = await db.Zones
            .AsNoTracking()
            .SingleOrDefaultAsync(z => z.Id == id, ct)
            .ConfigureAwait(false);

        return zone is null
            ? Result.Failure<ZoneSummary>(Error.NotFound(CoreErrorCodes.ZoneNotFound, "Zone not found."))
            : Result.Success(ToSummary(zone));
    }

    public async Task<Result<ZoneSummary>> RenameAsync(
        Guid id,
        string nameAr,
        string? nameEn,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                "core.zone_id_invalid", "Zone ID cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn))
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                CoreErrorCodes.ZoneNameRequired, "Zone name in Arabic or English is required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ZoneSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var zone = await db.Zones
            .SingleOrDefaultAsync(z => z.Id == id, ct)
            .ConfigureAwait(false);

        if (zone is null)
        {
            return Result.Failure<ZoneSummary>(Error.NotFound(
                CoreErrorCodes.ZoneNotFound, "Zone not found."));
        }

        if (expectedRowVersion.HasValue && zone.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({zone.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            zone.Rename(string.IsNullOrWhiteSpace(nameAr) ? nameEn! : nameAr, nameEn);
            zone.UpdatedAt = clock.UtcNow.UtcDateTime;

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(zone));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<ZoneSummary>> ArchiveAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                "core.zone_id_invalid", "Zone ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ZoneSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var hasActiveChildren = await db.Zones
            .AnyAsync(z => z.ParentId == id && z.Status == ZoneStatus.Active, ct)
            .ConfigureAwait(false);
        if (hasActiveChildren)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                CoreErrorCodes.ZoneHasActiveChildren, "Cannot archive a zone that has active child zones."));
        }

        // BR-COR-18 / BR-COR-39: live work packages here, or open items elsewhere, block archiving.
        var hasWorkPackages = await db.WorkPackages
            .AnyAsync(wp => wp.ZoneId == id && wp.Status != WorkPackageStatus.Archived, ct)
            .ConfigureAwait(false);
        var usage = await _usage.CheckAsync(ReferenceEntityTypes.Zone, id, ct).ConfigureAwait(false);
        if (usage.IsFailure)
        {
            return Result.Failure<ZoneSummary>(usage.Error);
        }

        if (hasWorkPackages || usage.Value.Any(u => u.OpenCount > 0))
        {
            return Result.Failure<ZoneSummary>(Error.Conflict(
                CoreErrorCodes.ZoneInUse, "Cannot archive a zone that is still in use."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var zone = await db.Zones
            .SingleOrDefaultAsync(z => z.Id == id, ct)
            .ConfigureAwait(false);

        if (zone is null)
        {
            return Result.Failure<ZoneSummary>(Error.NotFound(
                CoreErrorCodes.ZoneNotFound, "Zone not found."));
        }

        if (expectedRowVersion.HasValue && zone.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({zone.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            zone.Archive();
            zone.UpdatedAt = clock.UtcNow.UtcDateTime;

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(zone));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
    }

    public async Task<Result<ZoneSummary>> MoveAsync(
        Guid id,
        MoveZoneRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                "core.zone_id_invalid", "Zone ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ZoneSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (request.NewParentId == id)
        {
            return Result.Failure<ZoneSummary>(Error.Validation(
                CoreErrorCodes.ZoneCycle, "A zone cannot be moved under itself."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var zone = await db.Zones
            .SingleOrDefaultAsync(z => z.Id == id, ct)
            .ConfigureAwait(false);

        if (zone is null)
        {
            return Result.Failure<ZoneSummary>(Error.NotFound(
                CoreErrorCodes.ZoneNotFound, "Zone not found."));
        }

        if (expectedRowVersion.HasValue && zone.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({zone.RowVersion}) does not match the supplied If-Match precondition."));
        }

        var projectZones = await db.Zones
            .Where(z => z.ProjectId == zone.ProjectId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var byId = projectZones.ToDictionary(z => z.Id);

        ProjectZone? newParent = null;
        if (request.NewParentId.HasValue)
        {
            if (!byId.TryGetValue(request.NewParentId.Value, out newParent))
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                return Result.Failure<ZoneSummary>(Error.NotFound(
                    CoreErrorCodes.ZoneNotFound, "Target parent zone not found in this project."));
            }

            if (newParent.Status == ZoneStatus.Archived)
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                return Result.Failure<ZoneSummary>(Error.Validation(
                    CoreErrorCodes.ZoneParentInvalid, "Cannot move a zone under an archived parent zone."));
            }

            // Detect cycles: walk up from newParent to root
            var cursor = newParent;
            while (cursor is not null)
            {
                if (cursor.Id == id)
                {
                    await transaction.RollbackAsync(ct).ConfigureAwait(false);
                    return Result.Failure<ZoneSummary>(Error.Validation(
                        CoreErrorCodes.ZoneCycle, "Cannot move a zone under its own descendant."));
                }

                cursor = cursor.ParentId.HasValue && byId.TryGetValue(cursor.ParentId.Value, out var next)
                    ? next
                    : null;
            }
        }

        var newDepth = newParent is null ? 1 : newParent.Depth + 1;
        var newPath = newParent is null ? $"/{zone.Code}" : $"{newParent.Path}/{zone.Code}";
        var oldDepth = zone.Depth;
        var depthDelta = newDepth - oldDepth;

        // Gather subtree in BFS order from zone so parent paths are updated before children
        var childrenLookup = projectZones
            .Where(z => z.ParentId.HasValue)
            .GroupBy(z => z.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var descendants = new List<(ProjectZone Child, string NewPath, int NewDepth)>();
        var queue = new Queue<(Guid ParentId, string ParentPath)>();
        queue.Enqueue((zone.Id, newPath));

        while (queue.Count > 0)
        {
            var (currentParentId, currentParentPath) = queue.Dequeue();
            if (!childrenLookup.TryGetValue(currentParentId, out var children))
            {
                continue;
            }

            foreach (var child in children)
            {
                var childNewDepth = child.Depth + depthDelta;
                if (childNewDepth is < 1 or > 5)
                {
                    await transaction.RollbackAsync(ct).ConfigureAwait(false);
                    return Result.Failure<ZoneSummary>(Error.Validation(
                        CoreErrorCodes.ZoneDepthExceeded,
                        "Moving this zone would cause a descendant to exceed depth 5."));
                }

                var childNewPath = $"{currentParentPath}/{child.Code}";
                descendants.Add((child, childNewPath, childNewDepth));
                queue.Enqueue((child.Id, childNewPath));
            }
        }

        try
        {
            var now = clock.UtcNow.UtcDateTime;
            zone.Move(request.NewParentId, newPath, newDepth, request.SortOrder);
            zone.UpdatedAt = now;

            foreach (var (child, childPath, childDepth) in descendants)
            {
                child.UpdateHierarchy(childPath, childDepth);
                child.UpdatedAt = now;
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(zone));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ZoneSummary>(Error.Validation(ex.Code, ex.Message));
        }
    }

    private static ZoneSummary ToSummary(ProjectZone zone) => new(
        Id: zone.Id,
        ProjectId: zone.ProjectId,
        ParentId: zone.ParentId,
        Code: zone.Code,
        NameAr: zone.NameAr,
        NameEn: zone.NameEn,
        ZoneType: zone.ZoneType.ToDbValue(),
        Status: zone.Status.ToDbValue(),
        Path: zone.Path,
        Depth: zone.Depth,
        SortOrder: zone.SortOrder,
        LevelNo: zone.LevelNo,
        GrossAreaM2: zone.GrossAreaM2,
        RowVersion: zone.RowVersion);
}
