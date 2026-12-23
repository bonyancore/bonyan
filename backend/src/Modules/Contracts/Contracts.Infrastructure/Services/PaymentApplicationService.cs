using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Contracts.Events;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Core.Domain.Calculation;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Contracts.Infrastructure.Services;

public sealed class PaymentApplicationService(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IProjectVisibilityService projectVisibility,
    IContractsPlatformGateway platformGateway,
    TimeProvider timeProvider,
    IPaymentApplicationReceivableQuery? receivableQuery = null) : IPaymentApplicationService
{
    public async Task<Result<IReadOnlyList<PaymentApplicationSummaryDto>>> ListAsync(
        Guid actorId,
        Guid? contractId,
        Guid? projectId,
        string? status,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<PaymentApplicationSummaryDto>>(TenantRequiredError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (projectId.HasValue && !vis.CanAccess(projectId.Value))
        {
            return Result.Success<IReadOnlyList<PaymentApplicationSummaryDto>>(Array.Empty<PaymentApplicationSummaryDto>());
        }

        IQueryable<PaymentApplication> query = db.PaymentApplications.AsNoTracking();

        if (!vis.ViewAll)
        {
            if (vis.VisibleProjectIds.Count == 0)
            {
                return Result.Success<IReadOnlyList<PaymentApplicationSummaryDto>>(Array.Empty<PaymentApplicationSummaryDto>());
            }

            var allowed = vis.VisibleProjectIds;
            query = query.Where(a => allowed.Contains(a.ProjectId));
        }

        if (contractId.HasValue)
        {
            query = query.Where(a => a.ContractId == contractId.Value);
        }

        if (projectId.HasValue)
        {
            query = query.Where(a => a.ProjectId == projectId.Value);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!ContractEnumExtensions.TryParseApplicationStatus(status, out var parsedStatus))
            {
                return Result.Failure<IReadOnlyList<PaymentApplicationSummaryDto>>(Error.Validation(
                    ContractsErrorCodes.HeaderInvalid,
                    ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
            }

            query = query.Where(a => a.Status == parsedStatus);
        }

        var items = await query
            .Include(a => a.Certificate)
            .OrderByDescending(a => a.PeriodNo)
            .ThenByDescending(a => a.RevisionNo)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var receivables = await LoadReceivablesAsync(items.Select(a => a.Id).ToList(), ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<PaymentApplicationSummaryDto>>(
            items.Select(a =>
            {
                receivables.TryGetValue(a.Id, out var receivable);
                return a.ToSummaryDto(includeAmounts, receivable);
            }).ToList());
    }

    public async Task<Result<PaymentApplicationListPageDto>> SearchAsync(
        Guid actorId,
        Guid? contractId,
        Guid? projectId,
        string? status,
        string? search,
        int page,
        int pageSize,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationListPageDto>(TenantRequiredError());
        }

        if (page < 1 || pageSize is < 1 or > 100)
        {
            return Result.Failure<PaymentApplicationListPageDto>(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                "page must be at least 1 and pageSize must be between 1 and 100."));
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (projectId.HasValue && !vis.CanAccess(projectId.Value))
        {
            return Result.Success(new PaymentApplicationListPageDto([], page, pageSize, 0));
        }

        IQueryable<PaymentApplication> query = db.PaymentApplications.AsNoTracking();

        if (!vis.ViewAll)
        {
            if (vis.VisibleProjectIds.Count == 0)
            {
                return Result.Success(new PaymentApplicationListPageDto([], page, pageSize, 0));
            }

            var allowed = vis.VisibleProjectIds;
            query = query.Where(a => allowed.Contains(a.ProjectId));
        }

        if (contractId.HasValue)
        {
            query = query.Where(a => a.ContractId == contractId.Value);
        }

        if (projectId.HasValue)
        {
            query = query.Where(a => a.ProjectId == projectId.Value);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!ContractEnumExtensions.TryParseApplicationStatus(status, out var parsedStatus))
            {
                return Result.Failure<PaymentApplicationListPageDto>(Error.Validation(
                    ContractsErrorCodes.HeaderInvalid,
                    ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
            }

            query = query.Where(a => a.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(a =>
                EF.Functions.ILike(a.ApplicationNumber, term, "\\") ||
                (a.Certificate != null && EF.Functions.ILike(a.Certificate.CertificateNumber, term, "\\")));
        }

        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query
            .Include(a => a.Certificate)
            .OrderByDescending(a => a.PeriodNo)
            .ThenByDescending(a => a.RevisionNo)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var receivables = await LoadReceivablesAsync(items.Select(a => a.Id).ToList(), ct).ConfigureAwait(false);
        var dtos = items.Select(a =>
        {
            receivables.TryGetValue(a.Id, out var receivable);
            return a.ToSummaryDto(includeAmounts, receivable);
        }).ToList();

        return Result.Success(new PaymentApplicationListPageDto(dtos, page, pageSize, totalCount));
    }

    public async Task<Result<PaymentApplicationDetailDto>> GetAsync(
        Guid actorId,
        Guid applicationId,
        bool includeAmounts,
        bool includeDetails = true,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails, asNoTracking: true, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        var receivables = await LoadReceivablesAsync(new[] { app.Id }, ct).ConfigureAwait(false);
        receivables.TryGetValue(app.Id, out var receivable);
        return Result.Success(app.ToDetailDto(includeAmounts, includeDetails, receivable));
    }

    private async Task<IReadOnlyDictionary<Guid, PaymentApplicationReceivableInfo>> LoadReceivablesAsync(
        IReadOnlyCollection<Guid> applicationIds,
        CancellationToken ct)
    {
        if (receivableQuery is null || !tenantContext.HasTenant || applicationIds.Count == 0)
        {
            return new Dictionary<Guid, PaymentApplicationReceivableInfo>();
        }

        return await receivableQuery
            .GetByApplicationIdsAsync(tenantContext.Current.Value, applicationIds, ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<PaymentApplicationDetailDto>> CreateAsync(
        Guid contractId,
        Guid actorId,
        CreatePaymentApplicationRequest request,
        bool canSkipSequence,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var contract = await db.Contracts
            .Include(c => c.Versions)
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        if (contract.Status is not (ContractStatus.Signed or ContractStatus.Active))
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.Conflict(
                ContractsErrorCodes.ContractNotActive,
                ContractsErrorCodes.English(ContractsErrorCodes.ContractNotActive)));
        }

        var terms = contract.Versions.FirstOrDefault(v => v.IsCurrent)
            ?? contract.Versions.OrderByDescending(v => v.Version).FirstOrDefault();

        if (terms is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.NotFound(
                ContractsErrorCodes.VersionNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.VersionNotFound)));
        }

        var sheet = await db.MeasurementSheets
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == request.MeasurementSheetId && s.ContractId == contractId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.NotFound(
                ContractsErrorCodes.SheetNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetNotFound)));
        }

        if (sheet.Status != MeasurementStatus.Verified)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.Conflict(
                ContractsErrorCodes.SheetNotVerified,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetNotVerified)));
        }

        var existingApps = await db.PaymentApplications
            .Include(a => a.Certificate)
            .Where(a => a.ContractId == contractId && a.Status != ApplicationStatus.Cancelled)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // BR-CON-12: only one open application per contract at a time
        var hasOpenApp = existingApps.Any(a =>
            a.Status is ApplicationStatus.Draft
                or ApplicationStatus.PendingReview
                or ApplicationStatus.Reviewed
                or ApplicationStatus.Submitted
                or ApplicationStatus.Returned);

        if (hasOpenApp)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.Conflict(
                ContractsErrorCodes.ApplicationOpenExists,
                ContractsErrorCodes.English(ContractsErrorCodes.ApplicationOpenExists)));
        }

        // BR-CON-12: sequential period unless explicitly skipped with permission & reason
        if (sheet.PeriodNo > 1)
        {
            var prevCertified = existingApps.Any(a =>
                a.PeriodNo == sheet.PeriodNo - 1
                && a.Status is ApplicationStatus.Certified
                    or ApplicationStatus.Invoiced
                    or ApplicationStatus.PartiallyCollected
                    or ApplicationStatus.Collected);

            if (!prevCertified && !(canSkipSequence && request.SkipSequence && !string.IsNullOrWhiteSpace(request.SkipSequenceReason)))
            {
                return Result.Failure<PaymentApplicationDetailDto>(Error.Conflict(
                    ContractsErrorCodes.PeriodSequenceBroken,
                    ContractsErrorCodes.English(ContractsErrorCodes.PeriodSequenceBroken)));
            }
        }

        var retentionEntries = await db.RetentionLedgerEntries
            .AsNoTracking()
            .Where(e => e.ContractId == contractId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var (advanceOutstanding, retentionHeld, previousCertifiedGross) =
            ComputeContractBalances(terms, existingApps, retentionEntries);

        var pairsResult = BuildLinePairs(sheet, contract.BoqItems);
        if (pairsResult.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(pairsResult.Error);
        }

        var appId = Guid.CreateVersion7();
        var now = timeProvider.GetUtcNow();

        var isRelational = db.Database.IsRelational();
        await using var tx = isRelational
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;
        var dbConn = isRelational ? db.Database.GetDbConnection() : null!;
        var dbTx = isRelational ? tx!.GetDbTransaction() : null!;

        var appNumber = await platformGateway.AllocateDocumentNumberAsync(
            dbConn,
            dbTx,
            ContractsNumberSeriesCodes.PaymentApplication,
            "payment_application",
            appId,
            contract.ProjectId,
            ct).ConfigureAwait(false);

        var createResult = PaymentApplication.CreateDraft(
            tenantContext.Current,
            contractId,
            contract.ProjectId,
            appNumber,
            revisionNo: 0,
            sheet.PeriodNo,
            sheet.Id,
            sheet.PeriodStart,
            sheet.PeriodEnd,
            contract.Currency,
            terms,
            advanceOutstanding,
            retentionHeld,
            previousCertifiedGross,
            pairsResult.Value,
            request.Deductions,
            actorId,
            now,
            explicitId: appId);

        if (createResult.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(createResult.Error);
        }

        var lockRes = sheet.LockForApplication(appId, actorId, now);
        if (lockRes.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(lockRes.Error);
        }

        db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
            tenantContext.Current,
            sheet.Id,
            "locked",
            actorId,
            now,
            MeasurementStatus.Verified.ToDbString(),
            MeasurementStatus.Locked.ToDbString(),
            $"{{\"applicationId\":\"{appId}\"}}"));

        db.PaymentApplications.Add(createResult.Value);
        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            appId,
            "created",
            actorId,
            now,
            null,
            ApplicationStatus.Draft.ToDbString(),
            null));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (tx is not null)
        {
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(createResult.Value.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationDetailDto>> UpdateHeaderAsync(
        Guid applicationId,
        Guid actorId,
        UpdatePaymentApplicationHeaderRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        var res = app.UpdateHeader(
            request.ExpectedCertificationDate,
            request.SubmissionChannel,
            request.AcknowledgeOverBoq,
            actorId,
            timeProvider.GetUtcNow());

        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationDetailDto>> ReplaceDeductionsAsync(
        Guid applicationId,
        Guid actorId,
        ReplaceDeductionsRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        var ctxResult = await LoadCalculationContextAsync(app, ct).ConfigureAwait(false);
        if (ctxResult.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(ctxResult.Error);
        }

        var oldDeductions = app.Deductions.ToList();
        var (terms, advOut, retHeld, _) = ctxResult.Value;
        var res = app.ReplaceDeductions(
            request.Deductions, terms, advOut, retHeld, actorId, timeProvider.GetUtcNow());

        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        db.PaymentApplicationDeductions.RemoveRange(oldDeductions);
        db.PaymentApplicationDeductions.AddRange(app.Deductions);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationDetailDto>> RecalculateAsync(
        Guid applicationId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        var ctxResult = await LoadCalculationContextAsync(app, ct).ConfigureAwait(false);
        if (ctxResult.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(ctxResult.Error);
        }

        var oldLines = app.Lines.ToList();
        var (terms, advOut, retHeld, pairs) = ctxResult.Value;
        var res = app.Recalculate(terms, advOut, retHeld, pairs, actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        db.PaymentApplicationLines.RemoveRange(oldLines);
        db.PaymentApplicationLines.AddRange(app.Lines);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationReadinessDto>> CheckReadinessAsync(
        Guid actorId,
        Guid applicationId,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationReadinessDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: true, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationReadinessDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationReadinessDto>(ProjectAccessDeniedError());
        }

        return Result.Success(app.CheckReadiness());
    }

    public async Task<Result<PaymentApplicationDetailDto>> RequestReviewAsync(
        Guid applicationId,
        Guid actorId,
        RequestReviewRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        var previousStatus = app.Status.ToDbString();
        var res = app.RequestReview(actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        var isRelational = db.Database.IsRelational();
        await using var tx = isRelational
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;
        var dbConn = isRelational ? db.Database.GetDbConnection() : null!;
        var dbTx = isRelational ? tx!.GetDbTransaction() : null!;

        var approval = await platformGateway.RequestApprovalAsync(
            dbConn,
            dbTx,
            ContractsApprovalRecordTypes.PaymentApplication,
            actorId,
            app.Id,
            app.ProjectId,
            app.PayableAmount,
            app.Currency,
            $"{app.ApplicationNumber}-R{app.RevisionNo}",
            ct).ConfigureAwait(false);

        if (approval.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(approval.Error);
        }

        app.AttachApprovalInstance(approval.Value);
        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            applicationId,
            "review_requested",
            actorId,
            timeProvider.GetUtcNow(),
            previousStatus,
            app.Status.ToDbString(),
            null));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (tx is not null)
        {
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationDetailDto>> ApproveReviewAsync(
        Guid applicationId,
        Guid actorId,
        ReviewDecisionRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        if (actorId == app.PreparedBy)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.Forbidden(
                ContractsErrorCodes.SelfApprovalNotAllowed,
                ContractsErrorCodes.English(ContractsErrorCodes.SelfApprovalNotAllowed)));
        }

        if (app.ApprovalInstanceId is { } approvalInstanceId)
        {
            var instance = await platformGateway.GetApprovalAsync(approvalInstanceId, ct).ConfigureAwait(false);
            if (instance is not null && string.Equals(instance.Status, "pending", StringComparison.OrdinalIgnoreCase))
            {
                var decide = await platformGateway.DecideApprovalAsync(
                    approvalInstanceId,
                    approve: true,
                    request?.Comment,
                    instance.RowVersion,
                    actorId,
                    ct).ConfigureAwait(false);

                if (decide.IsFailure)
                {
                    return Result.Failure<PaymentApplicationDetailDto>(decide.Error);
                }
            }
        }

        var previousStatus = app.Status.ToDbString();
        var res = app.ApproveReview(actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            applicationId,
            "review_approved",
            actorId,
            timeProvider.GetUtcNow(),
            previousStatus,
            app.Status.ToDbString(),
            request?.Comment));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationDetailDto>> RejectReviewAsync(
        Guid applicationId,
        Guid actorId,
        ReviewDecisionRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        if (app.ApprovalInstanceId is { } approvalInstanceId)
        {
            var instance = await platformGateway.GetApprovalAsync(approvalInstanceId, ct).ConfigureAwait(false);
            if (instance is not null && string.Equals(instance.Status, "pending", StringComparison.OrdinalIgnoreCase))
            {
                var decide = await platformGateway.DecideApprovalAsync(
                    approvalInstanceId,
                    approve: false,
                    request?.Comment,
                    instance.RowVersion,
                    actorId,
                    ct).ConfigureAwait(false);

                if (decide.IsFailure)
                {
                    return Result.Failure<PaymentApplicationDetailDto>(decide.Error);
                }
            }
        }

        var previousStatus = app.Status.ToDbString();
        var res = app.RejectReview(actorId, request?.Comment, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            applicationId,
            "review_rejected",
            actorId,
            timeProvider.GetUtcNow(),
            previousStatus,
            app.Status.ToDbString(),
            request?.Comment));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result> ApplyApprovalOutcomeAsync(
        Guid applicationId,
        Guid approvalInstanceId,
        bool approved,
        Guid actorId,
        string? comment,
        CancellationToken ct = default)
    {
        var app = await db.PaymentApplications
            .FirstOrDefaultAsync(a => a.Id == applicationId, ct)
            .ConfigureAwait(false);

        if (app is null)
        {
            return Result.Failure(AppNotFoundError());
        }

        var now = timeProvider.GetUtcNow();
        var res = approved
            ? app.ApproveReview(actorId, now)
            : app.RejectReview(actorId, comment, now);

        if (res.IsFailure)
        {
            return res;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<PaymentApplicationDetailDto>> SubmitAsync(
        Guid applicationId,
        Guid actorId,
        SubmitPaymentApplicationRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        var previousStatus = app.Status.ToDbString();
        var now = timeProvider.GetUtcNow();
        var res = app.Submit(request.SubmissionChannel, request.ExpectedCertificationDate, actorId, now);
        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        var outbox = new EfOutboxWriter(db, tenantContext);
        outbox.Publish(
            res.Value,
            projectId: app.ProjectId,
            actorId: actorId);

        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            applicationId,
            "submitted",
            actorId,
            now,
            previousStatus,
            ApplicationStatus.Submitted.ToDbString(),
            null));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationDetailDto>> ReturnAsync(
        Guid applicationId,
        Guid actorId,
        ReturnPaymentApplicationRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        var previousStatus = app.Status.ToDbString();
        var now = timeProvider.GetUtcNow();
        var res = app.ReturnFromClient(request.Reason, actorId, now);
        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        // Spec 09 §5.2: returning application unlocks the measurement sheet back to Verified
        var sheet = await db.MeasurementSheets
            .FirstOrDefaultAsync(s => s.Id == app.MeasurementSheetId, ct)
            .ConfigureAwait(false);

        if (sheet is not null && sheet.Status == MeasurementStatus.Locked && sheet.LockedByApplicationId == app.Id)
        {
            sheet.UnlockFromReturnedApplication(app.Id, actorId, now);
            db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
                tenantContext.Current,
                sheet.Id,
                "unlocked",
                actorId,
                now,
                MeasurementStatus.Locked.ToDbString(),
                MeasurementStatus.Verified.ToDbString(),
                $"{{\"applicationId\":\"{app.Id}\"}}"));
        }

        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            applicationId,
            "returned",
            actorId,
            now,
            previousStatus,
            ApplicationStatus.Returned.ToDbString(),
            request.Reason));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationDetailDto>> ReviseAsync(
        Guid applicationId,
        Guid actorId,
        RevisePaymentApplicationRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        if (app.Status != ApplicationStatus.Returned)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.Conflict(
                ContractsErrorCodes.NotReturned,
                ContractsErrorCodes.English(ContractsErrorCodes.NotReturned)));
        }

        // Prevent duplicate revisions or concurrent open applications for the same contract/period
        var alreadyRevisedOrOpen = await db.PaymentApplications
            .AsNoTracking()
            .AnyAsync(
                a => a.ContractId == app.ContractId
                     && a.Id != app.Id
                     && a.Status != ApplicationStatus.Cancelled
                     && (a.SupersedesId == app.Id
                         || (a.ApplicationNumber == app.ApplicationNumber && a.RevisionNo > app.RevisionNo)
                         || a.Status == ApplicationStatus.Draft
                         || a.Status == ApplicationStatus.PendingReview
                         || a.Status == ApplicationStatus.Reviewed
                         || a.Status == ApplicationStatus.Submitted),
                ct)
            .ConfigureAwait(false);

        if (alreadyRevisedOrOpen)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.Conflict(
                ContractsErrorCodes.ApplicationOpenExists,
                ContractsErrorCodes.English(ContractsErrorCodes.ApplicationOpenExists)));
        }

        var sheet = await db.MeasurementSheets
            .FirstOrDefaultAsync(s => s.Id == app.MeasurementSheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.NotFound(
                ContractsErrorCodes.SheetNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetNotFound)));
        }

        if (sheet.Status != MeasurementStatus.Verified)
        {
            return Result.Failure<PaymentApplicationDetailDto>(Error.Conflict(
                ContractsErrorCodes.SheetNotVerified,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetNotVerified)));
        }

        var ctxResult = await LoadCalculationContextAsync(app, ct).ConfigureAwait(false);
        if (ctxResult.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(ctxResult.Error);
        }

        var (terms, advOut, retHeld, pairs) = ctxResult.Value;
        var now = timeProvider.GetUtcNow();
        var revRes = app.CreateRevision(terms, advOut, retHeld, pairs, actorId, now);
        if (revRes.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(revRes.Error);
        }

        var lockRes = sheet.LockForApplication(revRes.Value.Id, actorId, now);
        if (lockRes.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(lockRes.Error);
        }

        db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
            tenantContext.Current,
            sheet.Id,
            "locked",
            actorId,
            now,
            MeasurementStatus.Verified.ToDbString(),
            MeasurementStatus.Locked.ToDbString(),
            $"{{\"applicationId\":\"{revRes.Value.Id}\"}}"));

        db.PaymentApplications.Add(revRes.Value);
        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            revRes.Value.Id,
            "revised",
            actorId,
            now,
            null,
            ApplicationStatus.Draft.ToDbString(),
            $"{{\"supersedesId\":\"{applicationId}\"}}"));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(revRes.Value.ToDetailDto(includeAmounts));
    }

    public async Task<Result<PaymentApplicationDetailDto>> CancelAsync(
        Guid applicationId,
        Guid actorId,
        CancelPaymentApplicationRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentApplicationDetailDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<PaymentApplicationDetailDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<PaymentApplicationDetailDto>(ProjectAccessDeniedError());
        }

        var previousStatus = app.Status.ToDbString();
        var now = timeProvider.GetUtcNow();
        var res = app.Cancel(actorId, now);
        if (res.IsFailure)
        {
            return Result.Failure<PaymentApplicationDetailDto>(res.Error);
        }

        var sheet = await db.MeasurementSheets
            .FirstOrDefaultAsync(s => s.Id == app.MeasurementSheetId, ct)
            .ConfigureAwait(false);

        if (sheet is not null && sheet.Status == MeasurementStatus.Locked && sheet.LockedByApplicationId == app.Id)
        {
            sheet.UnlockFromReturnedApplication(app.Id, actorId, now);
            db.MeasurementSheetRevisions.Add(MeasurementSheetRevision.Create(
                tenantContext.Current,
                sheet.Id,
                "unlocked",
                actorId,
                now,
                MeasurementStatus.Locked.ToDbString(),
                MeasurementStatus.Verified.ToDbString(),
                $"{{\"applicationId\":\"{app.Id}\"}}"));
        }

        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            applicationId,
            "cancelled",
            actorId,
            now,
            previousStatus,
            ApplicationStatus.Cancelled.ToDbString(),
            request?.Reason));

        new EfOutboxWriter(db, tenantContext).Publish(
            new PaymentApplicationCancelledV1(
                app.Id,
                app.ContractId,
                app.ProjectId,
                app.ApplicationNumber,
                request?.Reason),
            projectId: app.ProjectId,
            actorId: actorId);

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(app.ToDetailDto(includeAmounts));
    }

    public async Task<Result<CertificateDto>> RecordCertificationAsync(
        Guid applicationId,
        Guid actorId,
        RecordCertificationRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<CertificateDto>(TenantRequiredError());
        }

        var app = await LoadApplicationAsync(applicationId, includeDetails: true, asNoTracking: false, ct).ConfigureAwait(false);
        if (app is null)
        {
            return Result.Failure<CertificateDto>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<CertificateDto>(ProjectAccessDeniedError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.Versions)
            .FirstOrDefaultAsync(c => c.Id == app.ContractId, ct)
            .ConfigureAwait(false);

        var terms = contract?.Versions.FirstOrDefault(v => v.IsCurrent)
            ?? contract?.Versions.OrderByDescending(v => v.Version).FirstOrDefault();

        var paymentTermsDays = terms?.PaymentTermsDays ?? 30;
        var now = timeProvider.GetUtcNow();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var dbConn = db.Database.GetDbConnection();
        var dbTx = tx.GetDbTransaction();

        var certNumber = await platformGateway.AllocateDocumentNumberAsync(
            dbConn,
            dbTx,
            ContractsNumberSeriesCodes.Certificate,
            "certificate",
            Guid.CreateVersion7(),
            app.ProjectId,
            ct).ConfigureAwait(false);

        var res = app.RecordCertification(certNumber, paymentTermsDays, request, actorId, now);
        if (res.IsFailure)
        {
            return Result.Failure<CertificateDto>(res.Error);
        }

        db.Certificates.Add(app.Certificate!);

        if (app.Certificate is { CertifiedRetention: > 0m } cert)
        {
            var priorEntries = await db.RetentionLedgerEntries
                .AsNoTracking()
                .Where(e => e.ContractId == app.ContractId)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            var ledgerTotals = RetentionCalculator.ComputeLedgerTotals(priorEntries);
            var heldRes = RetentionLedgerEntry.CreateHeld(
                tenantContext.Current,
                app.ContractId,
                app.Id,
                cert.CertifiedRetention,
                ledgerTotals.CurrentBalance,
                request.CertifiedDate,
                actorId,
                now);

            if (heldRes.IsFailure)
            {
                return Result.Failure<CertificateDto>(heldRes.Error);
            }

            db.RetentionLedgerEntries.Add(heldRes.Value);
        }

        if (contract is not null)
        {
            var (advanceOutstanding, advanceReceived) =
                await GuaranteeService.ComputeRelease1AdvanceTotalsAsync(db, contract, ct).ConfigureAwait(false);
            var adjustedOutstanding = Math.Max(
                0m,
                Math.Round(
                    advanceOutstanding - app.Certificate!.CertifiedAdvanceRecovery,
                    4,
                    MidpointRounding.AwayFromZero));

            await GuaranteeService.UpdateReducingGuaranteesOnCertificationAsync(
                db,
                app.ContractId,
                adjustedOutstanding,
                advanceReceived,
                actorId,
                now,
                ct).ConfigureAwait(false);
        }

        var outbox = new EfOutboxWriter(db, tenantContext);
        outbox.Publish(
            res.Value,
            projectId: app.ProjectId,
            actorId: actorId);

        db.PaymentApplicationHistories.Add(PaymentApplicationHistory.Create(
            tenantContext.Current,
            applicationId,
            "certified",
            actorId,
            now,
            app.Status.ToDbString(),
            ApplicationStatus.Certified.ToDbString(),
            $"{{\"certificateId\":\"{app.Certificate!.Id}\"}}"));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);

        return Result.Success(app.Certificate!.ToDto(includeAmounts));
    }

    public async Task<Result<CertificateDto>> GetCertificateAsync(
        Guid actorId,
        Guid certificateId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<CertificateDto>(TenantRequiredError());
        }

        var cert = await db.Certificates
            .AsNoTracking()
            .Include(c => c.Differences)
            .FirstOrDefaultAsync(c => c.Id == certificateId, ct)
            .ConfigureAwait(false);

        if (cert is null)
        {
            return Result.Failure<CertificateDto>(Error.NotFound(
                ContractsErrorCodes.CertificateNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.CertificateNotFound)));
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(cert.ProjectId))
        {
            return Result.Failure<CertificateDto>(ProjectAccessDeniedError());
        }

        return Result.Success(cert.ToDto(includeAmounts));
    }

    private Task<PaymentApplication?> LoadApplicationAsync(
        Guid applicationId,
        bool includeDetails,
        bool asNoTracking,
        CancellationToken ct)
    {
        IQueryable<PaymentApplication> query = db.PaymentApplications;
        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        if (includeDetails)
        {
            query = query
                .Include(a => a.Lines)
                .Include(a => a.Deductions)
                .Include(a => a.Certificate!)
                .ThenInclude(c => c.Differences);
        }

        return query.FirstOrDefaultAsync(a => a.Id == applicationId, ct);
    }

    private async Task<Result<(
        ContractVersion Terms,
        decimal AdvanceOutstanding,
        decimal RetentionHeldToDate,
        IReadOnlyList<(MeasurementLine Measurement, BoqItem BoqItem)> Pairs)>> LoadCalculationContextAsync(
        PaymentApplication app,
        CancellationToken ct)
    {
        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.Versions)
            .Include(c => c.BoqItems)
            .FirstOrDefaultAsync(c => c.Id == app.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<(ContractVersion, decimal, decimal, IReadOnlyList<(MeasurementLine, BoqItem)>)>(ContractNotFoundError());
        }

        var terms = contract.Versions.FirstOrDefault(v => v.IsCurrent)
            ?? contract.Versions.OrderByDescending(v => v.Version).FirstOrDefault();

        if (terms is null)
        {
            return Result.Failure<(ContractVersion, decimal, decimal, IReadOnlyList<(MeasurementLine, BoqItem)>)>(
                Error.NotFound(ContractsErrorCodes.VersionNotFound, ContractsErrorCodes.English(ContractsErrorCodes.VersionNotFound)));
        }

        var sheet = await db.MeasurementSheets
            .AsNoTracking()
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == app.MeasurementSheetId, ct)
            .ConfigureAwait(false);

        if (sheet is null)
        {
            return Result.Failure<(ContractVersion, decimal, decimal, IReadOnlyList<(MeasurementLine, BoqItem)>)>(
                Error.NotFound(ContractsErrorCodes.SheetNotFound, ContractsErrorCodes.English(ContractsErrorCodes.SheetNotFound)));
        }

        var existingApps = await db.PaymentApplications
            .AsNoTracking()
            .Include(a => a.Certificate)
            .Where(a => a.ContractId == app.ContractId
                        && a.Id != app.Id
                        && a.Status != ApplicationStatus.Cancelled)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var retentionEntries = await db.RetentionLedgerEntries
            .AsNoTracking()
            .Where(e => e.ContractId == app.ContractId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var (advOut, retHeld, _) = ComputeContractBalances(terms, existingApps, retentionEntries);
        var pairsResult = BuildLinePairs(sheet, contract.BoqItems);
        if (pairsResult.IsFailure)
        {
            return Result.Failure<(ContractVersion, decimal, decimal, IReadOnlyList<(MeasurementLine, BoqItem)>)>(pairsResult.Error);
        }

        return Result.Success((terms, advOut, retHeld, pairsResult.Value));
    }

    private static (decimal AdvanceOutstanding, decimal RetentionHeldToDate, decimal PreviousCertifiedGross) ComputeContractBalances(
        ContractVersion terms,
        IReadOnlyList<PaymentApplication> priorApps,
        List<RetentionLedgerEntry> retentionEntries)
    {
        var initialAdvance = Math.Round(
            terms.ContractValue * (terms.AdvancePct / 100m),
            4,
            MidpointRounding.AwayFromZero);

        var certified = priorApps
            .Where(a => a.Certificate is not null)
            .Select(a => a.Certificate!)
            .ToList();

        var recoveredToDate = certified.Sum(c => c.CertifiedAdvanceRecovery);
        var advanceOutstanding = Math.Max(0m, Math.Round(initialAdvance - recoveredToDate, 4, MidpointRounding.AwayFromZero));
        var retentionHeldToDate = retentionEntries.Count > 0
            ? RetentionCalculator.ComputeLedgerTotals(retentionEntries).CurrentBalance
            : Math.Round(certified.Sum(c => c.CertifiedRetention), 4, MidpointRounding.AwayFromZero);
        var previousCertifiedGross = Math.Round(certified.Sum(c => c.CertifiedGross), 4, MidpointRounding.AwayFromZero);

        return (advanceOutstanding, retentionHeldToDate, previousCertifiedGross);
    }

    private static Result<IReadOnlyList<(MeasurementLine Measurement, BoqItem BoqItem)>> BuildLinePairs(
        MeasurementSheet sheet,
        IReadOnlyCollection<BoqItem> boqItems)
    {
        var boqById = boqItems.ToDictionary(b => b.Id);
        var list = new List<(MeasurementLine, BoqItem)>(sheet.Lines.Count);
        foreach (var line in sheet.Lines)
        {
            if (!boqById.TryGetValue(line.BoqItemId, out var boq))
            {
                return Result.Failure<IReadOnlyList<(MeasurementLine, BoqItem)>>(Error.NotFound(
                    ContractsErrorCodes.BoqItemNotFound,
                    ContractsErrorCodes.English(ContractsErrorCodes.BoqItemNotFound)));
            }

            list.Add((line, boq));
        }

        return Result.Success<IReadOnlyList<(MeasurementLine, BoqItem)>>(list);
    }

    public async Task<Result<IReadOnlyList<PaymentApplicationHistoryDto>>> GetHistoryAsync(
        Guid actorId,
        Guid applicationId,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<PaymentApplicationHistoryDto>>(TenantRequiredError());
        }

        var app = await db.PaymentApplications
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == applicationId, ct)
            .ConfigureAwait(false);

        if (app is null)
        {
            return Result.Failure<IReadOnlyList<PaymentApplicationHistoryDto>>(AppNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(app.ProjectId))
        {
            return Result.Failure<IReadOnlyList<PaymentApplicationHistoryDto>>(ProjectAccessDeniedError());
        }

        var entries = await db.PaymentApplicationHistories
            .AsNoTracking()
            .Where(h => h.ApplicationId == applicationId)
            .OrderByDescending(h => h.OccurredAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<PaymentApplicationHistoryDto>>(
            entries.Select(h => h.ToDto()).ToList());
    }

    private static Error TenantRequiredError() =>
        Error.Unauthorized("contracts.tenant_required", "Tenant context is required.");

    private static Error ContractNotFoundError() =>
        Error.NotFound(ContractsErrorCodes.ContractNotFound, ContractsErrorCodes.English(ContractsErrorCodes.ContractNotFound));

    private static Error AppNotFoundError() =>
        Error.NotFound(ContractsErrorCodes.ApplicationNotFound, ContractsErrorCodes.English(ContractsErrorCodes.ApplicationNotFound));

    private static Error ProjectAccessDeniedError() =>
        Error.Forbidden(ContractsErrorCodes.ProjectAccessDenied, ContractsErrorCodes.English(ContractsErrorCodes.ProjectAccessDenied));
}
