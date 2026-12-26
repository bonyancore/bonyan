using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.SavedViews;
using Construction.Platform.Core.Domain.SavedViews;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Platform.Infrastructure.SavedViews;

/// <summary>
/// PostgreSQL / EF Core persistence service for user-scoped and tenant-shared saved views (PLT-226/227).
/// </summary>
public sealed class PostgresSavedViewService : ISavedViewService
{
    private readonly PlatformDbContext _db;
    private readonly ITenantSetter _tenantSetter;
    private readonly TimeProvider _clock;

    public PostgresSavedViewService(
        PlatformDbContext db,
        ITenantSetter tenantSetter,
        TimeProvider? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _tenantSetter = tenantSetter ?? throw new ArgumentNullException(nameof(tenantSetter));
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<Result<SavedViewListResponse>> ListAsync(
        Guid tenantId,
        Guid actorId,
        string? module = null,
        string? viewKey = null,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<SavedViewListResponse>(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        string? normalizedModule = null;
        string? normalizedViewKey = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(module))
            {
                normalizedModule = SavedView.NormalizeModule(module);
            }

            if (!string.IsNullOrWhiteSpace(viewKey))
            {
                normalizedViewKey = SavedView.NormalizeViewKey(viewKey);
            }
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<SavedViewListResponse>(Error.Validation(ex.Code, ex.Message));
        }

        var tenant = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenant);

        var query = _db.SavedViews
            .AsNoTracking()
            .Where(v => v.TenantId == tenant && (v.UserId == actorId || v.IsShared));

        if (normalizedModule is not null)
        {
            query = query.Where(v => v.Module == normalizedModule);
        }

        if (normalizedViewKey is not null)
        {
            query = query.Where(v => v.ViewKey == normalizedViewKey);
        }

        var rows = await query
            .OrderByDescending(v => v.UserId == actorId && v.IsDefault)
            .ThenBy(v => v.IsShared)
            .ThenBy(v => v.Name)
            .ThenBy(v => v.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Result.Success(new SavedViewListResponse(rows.Select(v => MapDto(v, actorId)).ToArray()));
    }

    public async Task<Result<SavedViewDto>> GetAsync(
        Guid tenantId,
        Guid actorId,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<SavedViewDto>(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        var tenant = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenant);

        var view = await _db.SavedViews
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.TenantId == tenant && v.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (view is null)
        {
            return Result.Failure<SavedViewDto>(Error.NotFound(
                PlatformErrorCodes.SavedViewNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewNotFound)));
        }

        if (view.UserId != actorId && !view.IsShared)
        {
            return Result.Failure<SavedViewDto>(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        return Result.Success(MapDto(view, actorId));
    }

    public async Task<Result<SavedViewDto>> CreateAsync(
        Guid tenantId,
        Guid actorId,
        CreateSavedViewRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<SavedViewDto>(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        if (request.State.ValueKind != JsonValueKind.Object)
        {
            return Result.Failure<SavedViewDto>(Error.Validation(
                PlatformErrorCodes.SavedViewPayloadInvalid,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewPayloadInvalid)));
        }

        var now = _clock.GetUtcNow();
        SavedView entity;
        try
        {
            entity = SavedView.Create(
                Guid.NewGuid(),
                TenantId.From(tenantId),
                actorId,
                request.Module,
                request.ViewKey,
                request.Name,
                request.State.GetRawText(),
                request.IsShared,
                request.IsDefault,
                now);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<SavedViewDto>(Error.Validation(ex.Code, ex.Message));
        }

        var tenant = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenant);
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var candidateNames = await _db.SavedViews
            .AsNoTracking()
            .Where(v =>
                v.TenantId == tenant
                && v.UserId == actorId
                && v.Module == entity.Module
                && v.ViewKey == entity.ViewKey)
            .Select(v => v.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var nameConflict = candidateNames.Any(n =>
            string.Equals(n, entity.Name, StringComparison.OrdinalIgnoreCase));

        if (nameConflict)
        {
            return Result.Failure<SavedViewDto>(Error.Conflict(
                PlatformErrorCodes.SavedViewNameTaken,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewNameTaken)));
        }

        if (entity.IsDefault)
        {
            await ClearDefaultsAsync(tenant, actorId, entity.Module, entity.ViewKey, entity.Id, now, cancellationToken)
                .ConfigureAwait(false);
        }

        _db.SavedViews.Add(entity);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success(MapDto(entity, actorId));
    }

    public async Task<Result<SavedViewDto>> UpdateAsync(
        Guid tenantId,
        Guid actorId,
        Guid id,
        UpdateSavedViewRequest request,
        int? expectedRowVersion = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<SavedViewDto>(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        if (request.State.HasValue && request.State.Value.ValueKind != JsonValueKind.Object)
        {
            return Result.Failure<SavedViewDto>(Error.Validation(
                PlatformErrorCodes.SavedViewPayloadInvalid,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewPayloadInvalid)));
        }

        var tenant = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenant);
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var view = await _db.SavedViews
            .FirstOrDefaultAsync(v => v.TenantId == tenant && v.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (view is null)
        {
            return Result.Failure<SavedViewDto>(Error.NotFound(
                PlatformErrorCodes.SavedViewNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewNotFound)));
        }

        if (view.UserId != actorId)
        {
            return Result.Failure<SavedViewDto>(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        if (expectedRowVersion.HasValue && view.RowVersion != expectedRowVersion.Value)
        {
            return Result.Failure<SavedViewDto>(Error.PreconditionFailed(
                PlatformErrorCodes.PreconditionFailed,
                PlatformErrorCodes.English(PlatformErrorCodes.PreconditionFailed)));
        }

        var now = _clock.GetUtcNow();
        try
        {
            if (request.Name is not null)
            {
                var normalizedName = SavedView.NormalizeName(request.Name);
                var duplicateNames = await _db.SavedViews
                    .AsNoTracking()
                    .Where(v =>
                        v.TenantId == tenant
                        && v.UserId == actorId
                        && v.Module == view.Module
                        && v.ViewKey == view.ViewKey
                        && v.Id != view.Id)
                    .Select(v => v.Name)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                var duplicate = duplicateNames.Any(n =>
                    string.Equals(n, normalizedName, StringComparison.OrdinalIgnoreCase));

                if (duplicate)
                {
                    return Result.Failure<SavedViewDto>(Error.Conflict(
                        PlatformErrorCodes.SavedViewNameTaken,
                        PlatformErrorCodes.English(PlatformErrorCodes.SavedViewNameTaken)));
                }
            }

            if (request.IsDefault == true)
            {
                await ClearDefaultsAsync(tenant, actorId, view.Module, view.ViewKey, view.Id, now, cancellationToken)
                    .ConfigureAwait(false);
            }

            view.Update(
                request.Name,
                request.State?.GetRawText(),
                request.IsShared,
                request.IsDefault,
                now);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<SavedViewDto>(Error.Validation(ex.Code, ex.Message));
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success(MapDto(view, actorId));
    }

    public async Task<Result<SavedViewDto>> SetDefaultAsync(
        Guid tenantId,
        Guid actorId,
        Guid id,
        bool isDefault = true,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<SavedViewDto>(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        var tenant = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenant);
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var view = await _db.SavedViews
            .FirstOrDefaultAsync(v => v.TenantId == tenant && v.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (view is null)
        {
            return Result.Failure<SavedViewDto>(Error.NotFound(
                PlatformErrorCodes.SavedViewNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewNotFound)));
        }

        if (view.UserId != actorId)
        {
            return Result.Failure<SavedViewDto>(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        var now = _clock.GetUtcNow();
        if (isDefault)
        {
            await ClearDefaultsAsync(tenant, actorId, view.Module, view.ViewKey, view.Id, now, cancellationToken)
                .ConfigureAwait(false);
        }

        view.SetDefault(isDefault, now);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success(MapDto(view, actorId));
    }

    public async Task<Result> DeleteAsync(
        Guid tenantId,
        Guid actorId,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        var tenant = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenant);
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var view = await _db.SavedViews
            .FirstOrDefaultAsync(v => v.TenantId == tenant && v.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (view is null)
        {
            return Result.Failure(Error.NotFound(
                PlatformErrorCodes.SavedViewNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewNotFound)));
        }

        if (view.UserId != actorId)
        {
            return Result.Failure(Error.Forbidden(
                PlatformErrorCodes.SavedViewForbidden,
                PlatformErrorCodes.English(PlatformErrorCodes.SavedViewForbidden)));
        }

        _db.SavedViews.Remove(view);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }

    private async Task ClearDefaultsAsync(
        TenantId tenant,
        Guid actorId,
        string module,
        string viewKey,
        Guid excludeId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existingDefaults = await _db.SavedViews
            .Where(v =>
                v.TenantId == tenant
                && v.UserId == actorId
                && v.Module == module
                && v.ViewKey == viewKey
                && v.IsDefault
                && v.Id != excludeId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (existingDefaults.Count == 0)
        {
            return;
        }

        foreach (var existing in existingDefaults)
        {
            existing.SetDefault(false, now);
        }

        // Flush the cleared default before the caller promotes another view; the unique filtered
        // index ux_saved_views_user_default is checked per statement, not at transaction end.
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static SavedViewDto MapDto(SavedView entity, Guid actorId)
    {
        using var doc = JsonDocument.Parse(entity.StateJson);
        return new SavedViewDto(
            entity.Id,
            entity.UserId,
            entity.Module,
            entity.ViewKey,
            entity.Name,
            doc.RootElement.Clone(),
            entity.IsShared,
            entity.IsDefault,
            entity.UserId == actorId,
            entity.RowVersion,
            entity.CreatedAt,
            entity.UpdatedAt);
    }
}
