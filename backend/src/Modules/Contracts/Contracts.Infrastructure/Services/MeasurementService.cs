using System.Data.Common;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Contracts.Infrastructure.Services;

public sealed class MeasurementService(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IProjectVisibilityService projectVisibility,
    IContractsPlatformGateway platformGateway,
    TimeProvider timeProvider) : IMeasurementService
{
    public async Task<Result<IReadOnlyList<MeasurementSheetDto>>> ListByContractAsync(
        Guid actorId,
        Guid contractId,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<MeasurementSheetDto>>(TenantRequiredError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<IReadOnlyList<MeasurementSheetDto>>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<IReadOnlyList<MeasurementSheetDto>>(ProjectAccessDeniedError());
        }

        var sheets = await db.MeasurementSheets
            .AsNoTracking()
            .Where(s => s.ContractId == contractId)
            .OrderByDescending(s => s.PeriodNo)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<MeasurementSheetDto>>(
            sheets.Select(s => s.ToDto(includeLines: false)).ToList());
    }

    public async Task<Result<MeasurementSheetDto>> CreateAsync(
        Guid contractId,
        Guid actorId,
        CreateMeasurementSheetRequest request,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<MeasurementSheetDto>(TenantRequiredError());
        }

        var contract = await db.Contracts
            .Include(c => c.Versions)
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<MeasurementSheetDto>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<MeasurementSheetDto>(ProjectAccessDeniedError());
        }

        if (contract.Status is not (ContractStatus.Signed or ContractStatus.Active))
        {
            return Result.Failure<MeasurementSheetDto>(Error.Conflict(
                ContractsErrorCodes.ContractNotActive,
                ContractsErrorCodes.English(ContractsErrorCodes.ContractNotActive)));
        }

        var currentVersion = contract.Versions.FirstOrDefault(v => v.IsCurrent)
            ?? contract.Versions.OrderByDescending(v => v.Version).FirstOrDefault();

        if (currentVersion is null)
        {
            return Result.Failure<MeasurementSheetDto>(Error.NotFound(
                ContractsErrorCodes.VersionNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.VersionNotFound)));
        }

        var existingSheets = await db.MeasurementSheets
            .Include(s => s.Lines)
            .Where(s => s.ContractId == contractId)
            .OrderBy(s => s.PeriodNo)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var previousSheet = existingSheets.LastOrDefault();
        if (previousSheet is not null && previousSheet.Status != MeasurementStatus.Locked)
        {
            return Result.Failure<MeasurementSheetDto>(Error.Conflict(
                ContractsErrorCodes.PreviousSheetNotLocked,
                ContractsErrorCodes.English(ContractsErrorCodes.PreviousSheetNotLocked)));
        }

        var periodNo = (previousSheet?.PeriodNo ?? 0) + 1;
        var periodStart = previousSheet is not null
            ? previousSheet.PeriodEnd.AddDays(1)
            : currentVersion.StartDate;

        if (request.PeriodEnd < periodStart)
        {
            return Result.Failure<MeasurementSheetDto>(Error.Validation(
                ContractsErrorCodes.PeriodOverlap,
                ContractsErrorCodes.English(ContractsErrorCodes.PeriodOverlap)));
        }

        var pricedBoq = contract.BoqItems
            .Where(b => b.Kind.IsPricedLeaf())
            .OrderBy(b => b.SortOrder)
            .ToList();

        if (pricedBoq.Any(b => b.WorkPackageId is null || b.WorkPackageId == Guid.Empty))
        {
            return Result.Failure<MeasurementSheetDto>(Error.Validation(
                ContractsErrorCodes.BoqItemUnmapped,
                ContractsErrorCodes.English(ContractsErrorCodes.BoqItemUnmapped)));
        }

        var wpIds = pricedBoq.Select(b => b.WorkPackageId!.Value).Distinct().ToArray();

        // Latest verified fact per (WorkPackageId, ProgressRecordId) within [periodStart, PeriodEnd]
        var periodFacts = await db.ExecutedQuantityFacts
            .AsNoTracking()
            .Where(f => f.ProjectId == contract.ProjectId
                        && wpIds.Contains(f.WorkPackageId)
                        && f.IsVerified
                        && f.RecordedOn >= periodStart
                        && f.RecordedOn <= request.PeriodEnd)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var latestFactsByWp = periodFacts
            .GroupBy(f => (f.WorkPackageId, f.ProgressRecordId))
            .Select(g => g.OrderByDescending(x => x.Version).First())
            .GroupBy(f => f.WorkPackageId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var previousCumulativeByBoq = previousSheet?.Lines
            .ToDictionary(l => l.BoqItemId, l => l.CumulativeQty)
            ?? new Dictionary<Guid, decimal>();

        var sheetId = Guid.CreateVersion7();
        var now = timeProvider.GetUtcNow();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var dbConn = db.Database.GetDbConnection();
        var dbTx = tx.GetDbTransaction();

        var sheetNumber = await platformGateway.AllocateDocumentNumberAsync(
            dbConn,
            dbTx,
            ContractsNumberSeriesCodes.MeasurementSheet,
            "measurement_sheet",
            sheetId,
            contract.ProjectId,
            ct).ConfigureAwait(false);

        var createResult = MeasurementSheet.Create(
            tenantContext.Current,
            contractId,
            sheetNumber,
            periodNo,
            periodStart,
            request.PeriodEnd,
            actorId,
            now,
            explicitId: sheetId);

        if (createResult.IsFailure)
        {
            return Result.Failure<MeasurementSheetDto>(createResult.Error);
        }

        var sheet = createResult.Value;

        foreach (var boq in pricedBoq)
        {
            var prevQty = previousCumulativeByBoq.GetValueOrDefault(boq.Id, 0m);
            decimal? suggestedQty = null;
            Guid[]? sourceFactIds = null;

            if (boq.WorkPackageId is { } wpId && latestFactsByWp.TryGetValue(wpId, out var facts))
            {
                suggestedQty = Math.Round(facts.Sum(f => f.ExecutedQty), 4, MidpointRounding.AwayFromZero);
                sourceFactIds = facts.Select(f => f.Id).ToArray();
            }

            var initialQty = suggestedQty ?? 0m;
            sheet.AddLine(boq.Id, boq.UnitCode ?? "unit", prevQty, initialQty, suggestedQty, sourceFactIds, boq.CurrentQty);
        }

        db.MeasurementSheets.Add(sheet);
        db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
            tenantContext.Current,
            sheetId,
            "created",
            actorId,
            now,
            null,
            MeasurementStatus.Draft.ToDbString(),
            null));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);

        var boqLookup = pricedBoq.ToDictionary(b => b.Id);
        return Result.Success(sheet.ToDto(boqLookup, includeLines: true));
    }

    public async Task<Result<IReadOnlyList<MeasurementLineDto>>> GetLinesAsync(
        Guid actorId,
        Guid sheetId,
        bool overBoqOnly = false,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(TenantRequiredError());
        }

        var sheet = await db.MeasurementSheets
            .AsNoTracking()
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == sheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(SheetNotFoundError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == sheet.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(ProjectAccessDeniedError());
        }

        var boqLookup = contract.BoqItems.ToDictionary(b => b.Id);
        var lines = overBoqOnly
            ? sheet.Lines.Where(l => l.OverBoq)
            : sheet.Lines;

        return Result.Success<IReadOnlyList<MeasurementLineDto>>(
            lines.Select(l => l.ToDto(boqLookup.GetValueOrDefault(l.BoqItemId))).ToList());
    }

    public async Task<Result<MeasurementLineDto>> UpdateLineAsync(
        Guid sheetId,
        Guid lineId,
        Guid actorId,
        UpdateMeasurementLineRequest request,
        bool canCorrectNegative,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<MeasurementLineDto>(TenantRequiredError());
        }

        var sheet = await db.MeasurementSheets
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == sheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<MeasurementLineDto>(SheetNotFoundError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == sheet.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<MeasurementLineDto>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<MeasurementLineDto>(ProjectAccessDeniedError());
        }

        var line = sheet.Lines.FirstOrDefault(l => l.Id == lineId);
        if (line is null)
        {
            return Result.Failure<MeasurementLineDto>(Error.NotFound(
                ContractsErrorCodes.SheetLineNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetLineNotFound)));
        }

        var previousCurrentQty = line.CurrentQty;

        var boqItem = contract.BoqItems.FirstOrDefault(b => b.Id == line.BoqItemId);
        var boqQty = boqItem?.CurrentQty ?? 0m;

        var res = sheet.UpdateLineQuantity(
            lineId,
            request.CurrentQty,
            request.IsCorrection,
            request.CorrectionReason,
            canCorrectNegative,
            request.Notes,
            boqQty,
            actorId,
            timeProvider.GetUtcNow());

        if (res.IsFailure)
        {
            return Result.Failure<MeasurementLineDto>(res.Error);
        }

        db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
            tenantContext.Current,
            sheetId,
            "line_updated",
            actorId,
            timeProvider.GetUtcNow(),
            sheet.Status.ToDbString(),
            sheet.Status.ToDbString(),
            $"{{\"lineId\":\"{lineId}\",\"previousCurrentQty\":{previousCurrentQty},\"currentQty\":{request.CurrentQty}}}"));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(line.ToDto(boqItem));
    }

    public async Task<Result<IReadOnlyList<MeasurementLineDto>>> ApplySuggestionsAsync(
        Guid sheetId,
        Guid actorId,
        ApplySuggestionsRequest? request,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(TenantRequiredError());
        }

        var sheet = await db.MeasurementSheets
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == sheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(SheetNotFoundError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == sheet.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(ProjectAccessDeniedError());
        }

        var boqLookup = contract.BoqItems.ToDictionary(b => b.Id);
        var boqQtyLookup = contract.BoqItems.ToDictionary(b => b.Id, b => b.CurrentQty);

        var res = sheet.ApplySuggestions(request?.LineIds, boqQtyLookup, actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<IReadOnlyList<MeasurementLineDto>>(res.Error);
        }

        if (res.Value.Count > 0)
        {
            db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
                tenantContext.Current,
                sheetId,
                "suggestions_applied",
                actorId,
                timeProvider.GetUtcNow(),
                sheet.Status.ToDbString(),
                sheet.Status.ToDbString(),
                $"{{\"changedLineCount\":{res.Value.Count}}}"));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return Result.Success<IReadOnlyList<MeasurementLineDto>>(
            res.Value.Select(l => l.ToDto(boqLookup.GetValueOrDefault(l.BoqItemId))).ToList());
    }

    public async Task<Result<MeasurementLineDto>> VerifyLineAsync(
        Guid sheetId,
        Guid lineId,
        Guid actorId,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<MeasurementLineDto>(TenantRequiredError());
        }

        var sheet = await db.MeasurementSheets
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == sheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<MeasurementLineDto>(SheetNotFoundError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == sheet.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<MeasurementLineDto>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<MeasurementLineDto>(ProjectAccessDeniedError());
        }

        var res = sheet.VerifyLine(lineId, actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<MeasurementLineDto>(res.Error);
        }

        db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
            tenantContext.Current,
            sheetId,
            "line_verified",
            actorId,
            timeProvider.GetUtcNow(),
            sheet.Status.ToDbString(),
            sheet.Status.ToDbString(),
            $"{{\"lineId\":\"{lineId}\"}}"));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        var boqItem = contract.BoqItems.FirstOrDefault(b => b.Id == res.Value.BoqItemId);
        return Result.Success(res.Value.ToDto(boqItem));
    }

    public async Task<Result<MeasurementSheetDto>> VerifyAsync(
        Guid sheetId,
        Guid actorId,
        VerifyMeasurementSheetRequest? request,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<MeasurementSheetDto>(TenantRequiredError());
        }

        var sheet = await db.MeasurementSheets
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == sheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<MeasurementSheetDto>(SheetNotFoundError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == sheet.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<MeasurementSheetDto>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<MeasurementSheetDto>(ProjectAccessDeniedError());
        }

        var verifiedIds = request?.VerifiedLineIds is { Count: > 0 }
            ? request.VerifiedLineIds
            : sheet.Lines.Where(l => l.CurrentQty > 0m).Select(l => l.Id).ToArray();

        var res = sheet.Verify(verifiedIds, actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<MeasurementSheetDto>(res.Error);
        }

        db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
            tenantContext.Current,
            sheetId,
            "verified",
            actorId,
            timeProvider.GetUtcNow(),
            MeasurementStatus.Draft.ToDbString(),
            MeasurementStatus.Verified.ToDbString(),
            null));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        var boqLookup = contract.BoqItems.ToDictionary(b => b.Id);
        return Result.Success(sheet.ToDto(boqLookup, includeLines: true));
    }

    public async Task<Result<MeasurementSheetDto>> ReopenAsync(
        Guid sheetId,
        Guid actorId,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<MeasurementSheetDto>(TenantRequiredError());
        }

        var sheet = await db.MeasurementSheets
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == sheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<MeasurementSheetDto>(SheetNotFoundError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == sheet.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<MeasurementSheetDto>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<MeasurementSheetDto>(ProjectAccessDeniedError());
        }

        // Spec 09 §5.2 & §15.1 G12: cancelled and returned applications do not block reopening an unlocked sheet;
        // active/draft/pending_review/reviewed/submitted/certified/invoiced/collected applications still block reopening.
        var isReferenced = await db.PaymentApplications
            .AsNoTracking()
            .AnyAsync(
                a => a.MeasurementSheetId == sheet.Id
                     && a.Status != ApplicationStatus.Cancelled
                     && a.Status != ApplicationStatus.Returned,
                ct)
            .ConfigureAwait(false);

        var res = sheet.Reopen(isReferenced, actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<MeasurementSheetDto>(res.Error);
        }

        db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
            tenantContext.Current,
            sheetId,
            "reopened",
            actorId,
            timeProvider.GetUtcNow(),
            MeasurementStatus.Verified.ToDbString(),
            MeasurementStatus.Draft.ToDbString(),
            null));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        var boqLookup = contract.BoqItems.ToDictionary(b => b.Id);
        return Result.Success(sheet.ToDto(boqLookup, includeLines: true));
    }

    public async Task<Result<IReadOnlyList<MeasurementSheetRevisionDto>>> GetRevisionsAsync(
        Guid actorId,
        Guid sheetId,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<MeasurementSheetRevisionDto>>(TenantRequiredError());
        }

        var sheet = await db.MeasurementSheets
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<IReadOnlyList<MeasurementSheetRevisionDto>>(SheetNotFoundError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == sheet.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<IReadOnlyList<MeasurementSheetRevisionDto>>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<IReadOnlyList<MeasurementSheetRevisionDto>>(ProjectAccessDeniedError());
        }

        var revisions = await db.MeasurementSheetRevisions
            .AsNoTracking()
            .Where(r => r.SheetId == sheetId)
            .OrderByDescending(r => r.OccurredAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<MeasurementSheetRevisionDto>>(
            revisions.Select(r => r.ToDto()).ToList());
    }

    private static Error TenantRequiredError() =>
        Error.Unauthorized("contracts.tenant_required", "Tenant context is required.");

    private static Error ContractNotFoundError() =>
        Error.NotFound(ContractsErrorCodes.ContractNotFound, ContractsErrorCodes.English(ContractsErrorCodes.ContractNotFound));

    private static Error SheetNotFoundError() =>
        Error.NotFound(ContractsErrorCodes.SheetNotFound, ContractsErrorCodes.English(ContractsErrorCodes.SheetNotFound));

    private static Error ProjectAccessDeniedError() =>
        Error.Forbidden(ContractsErrorCodes.ProjectAccessDenied, ContractsErrorCodes.English(ContractsErrorCodes.ProjectAccessDenied));
}
