using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Settings;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

internal sealed class HolidayService(CoreDbContext db, ITenantContext tenantContext) : IHolidayService
{
    public async Task<IReadOnlyList<HolidayDto>> ListAsync(Guid? projectId = null, int? year = null, CancellationToken ct = default)
    {
        var query = db.Holidays.AsNoTracking();

        if (projectId.HasValue)
        {
            query = query.Where(h => h.ProjectId == projectId.Value || h.Scope == "company");
        }

        if (year.HasValue)
        {
            var start = new DateOnly(year.Value, 1, 1);
            var end = new DateOnly(year.Value, 12, 31);
            query = query.Where(h => h.HolidayDate >= start && h.HolidayDate <= end);
        }

        var rows = await query.OrderBy(h => h.HolidayDate).ToListAsync(ct).ConfigureAwait(false);
        return rows.Select(ToDto).ToArray();
    }

    public async Task<Result<HolidayDto>> CreateAsync(CreateHolidayRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normScope = request.Scope.Trim().ToLowerInvariant();
        var projectId = normScope == "project" ? request.ProjectId : null;

        var exists = await db.Holidays.AnyAsync(
            h => h.Scope == normScope && h.ProjectId == projectId && h.HolidayDate == request.HolidayDate,
            ct).ConfigureAwait(false);

        if (exists)
        {
            return Result.Failure<HolidayDto>(
                Error.Conflict(CoreErrorCodes.HolidayDuplicate, "A holiday entry already exists for this scope and date."));
        }

        var entity = Holiday.Create(
            Guid.CreateVersion7(),
            tenantContext.Current,
            normScope,
            request.HolidayDate,
            request.Kind,
            request.NameAr,
            request.NameEn,
            projectId);

        db.Holidays.Add(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(ToDto(entity));
    }

    public async Task<Result<HolidayDto>> UpdateAsync(Guid id, UpdateHolidayRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var entity = await db.Holidays.SingleOrDefaultAsync(h => h.Id == id, ct).ConfigureAwait(false);
        if (entity is null)
        {
            return Result.Failure<HolidayDto>(Error.NotFound(CoreErrorCodes.HolidayNotFound, "Holiday not found."));
        }

        entity.Update(request.Kind, request.NameAr, request.NameEn);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(ToDto(entity));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.Holidays.SingleOrDefaultAsync(h => h.Id == id, ct).ConfigureAwait(false);
        if (entity is null)
        {
            return Result.Failure(Error.NotFound(CoreErrorCodes.HolidayNotFound, "Holiday not found."));
        }

        db.Holidays.Remove(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success();
    }

    private static HolidayDto ToDto(Holiday h) => new(
        h.Id, h.Scope, h.ProjectId, h.HolidayDate, h.Kind, h.NameAr, h.NameEn);
}
