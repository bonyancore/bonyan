using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Contracts.Periods;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Core.Domain.Periods;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Ledger;

internal sealed class CostLedgerOperationsService(
    CostDbContext db,
    LedgerWriter writer) : ICostLedgerOperationsService
{
    public async Task<Result<IReadOnlyList<PostingSuspenseDto>>> ListSuspenseAsync(
        Guid projectId,
        Guid? periodId,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            return Result.Failure<IReadOnlyList<PostingSuspenseDto>>(Error.Validation(
                CostErrorCodes.LedgerProjectRequired, "cost.error.ledger_project_required"));
        }

        var query = db.PostingSuspenses
            .AsNoTracking()
            .Where(s => s.ProjectId == projectId);

        if (periodId is { } pid && pid != Guid.Empty)
        {
            query = query.Where(s => s.PeriodId == pid);
        }

        var rows = await query
            .OrderBy(s => s.CreatedAt)
            .Select(s => new PostingSuspenseDto(
                s.Id,
                s.ProjectId,
                s.PeriodId,
                s.Measure,
                s.Kind,
                s.Amount,
                s.Currency,
                s.FxRate,
                s.VatAmountBase,
                s.PostingDate,
                s.SourceType,
                s.SourceId,
                s.SourceLineId,
                s.SourceVersion,
                s.PostingKey,
                s.Reason,
                s.CreatedAt))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<PostingSuspenseDto>>(rows);
    }

    public async Task<Result<PostingResult>> ReplaySuspenseAsync(
        Guid suspenseId,
        ReplaySuspenseRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var mode = string.IsNullOrWhiteSpace(request.Mode)
            ? "roll_forward"
            : request.Mode.Trim().ToLowerInvariant();

        if (mode is not ("roll_forward" or "reopened_period"))
        {
            return Result.Failure<PostingResult>(Error.Validation(
                CostErrorCodes.SuspenseReplayModeInvalid, "cost.error.suspense_replay_mode_invalid"));
        }

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var parked = await db.PostingSuspenses
            .FirstOrDefaultAsync(s => s.Id == suspenseId, cancellationToken)
            .ConfigureAwait(false);

        if (parked is null)
        {
            return Result.Failure<PostingResult>(Error.NotFound(
                CostErrorCodes.SuspenseNotFound, "cost.error.suspense_not_found"));
        }

        Guid targetPeriodId;
        if (mode == "reopened_period")
        {
            if (parked.PeriodId is not { } originalPeriodId)
            {
                return Result.Failure<PostingResult>(Error.Conflict(
                    CostErrorCodes.PeriodClosed, "cost.error.period_closed"));
            }

            var period = await db.Periods
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == originalPeriodId, cancellationToken)
                .ConfigureAwait(false);

            if (period is null || period.Status != CostPeriodStatus.Open)
            {
                return Result.Failure<PostingResult>(Error.Conflict(
                    CostErrorCodes.PeriodClosed, "cost.error.period_closed"));
            }

            targetPeriodId = period.Id;
        }
        else if (request.TargetPeriodId is { } explicitTarget && explicitTarget != Guid.Empty)
        {
            var period = await db.Periods
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == explicitTarget && p.ProjectId == parked.ProjectId, cancellationToken)
                .ConfigureAwait(false);

            if (period is null || period.Status != CostPeriodStatus.Open)
            {
                return Result.Failure<PostingResult>(Error.Conflict(
                    CostErrorCodes.PeriodClosed, "cost.error.period_closed"));
            }

            targetPeriodId = period.Id;
        }
        else
        {
            var openPeriod = await db.Periods
                .AsNoTracking()
                .Where(p => p.ProjectId == parked.ProjectId && p.Status == CostPeriodStatus.Open)
                .OrderBy(p => p.Year).ThenBy(p => p.Month)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (openPeriod is null)
            {
                return Result.Failure<PostingResult>(Error.Conflict(
                    CostErrorCodes.NoOpenPeriodForRollForward, "cost.error.no_open_period_for_roll_forward"));
            }

            targetPeriodId = openPeriod.Id;
        }

        var draft = new LedgerEntryDraft(
            ProjectId: parked.ProjectId,
            WorkPackageId: null,
            CostCodeId: null,
            CostCategory: null,
            Measure: parked.Measure,
            Kind: parked.Kind,
            Amount: parked.Amount,
            Currency: parked.Currency,
            FxRate: parked.FxRate,
            VatAmountBase: parked.VatAmountBase,
            PostingDate: parked.PostingDate,
            SourceType: parked.SourceType,
            SourceId: parked.SourceId,
            SourceLineId: parked.SourceLineId,
            SourceVersion: parked.SourceVersion,
            PostingKey: parked.PostingKey,
            Reason: parked.Reason ?? $"Suspense replay ({mode})");

        try
        {
            var result = await writer.PostToPeriodAsync([draft], targetPeriodId, cancellationToken)
                .ConfigureAwait(false);
            db.PostingSuspenses.Remove(parked);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(result);
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<PostingResult>(Error.Validation(violation.Code, violation.Code));
        }
    }

    public async Task<Result<PostingResult>> CreateManualAccrualAsync(
        ManualAccrualRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.ProjectId == Guid.Empty)
        {
            return Result.Failure<PostingResult>(Error.Validation(
                CostErrorCodes.LedgerProjectRequired, "cost.error.ledger_project_required"));
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<PostingResult>(Error.Validation(
                CostErrorCodes.ManualAccrualReasonRequired, "cost.error.manual_accrual_reason_required"));
        }

        var accrualId = Guid.CreateVersion7();
        var postingKey = string.IsNullOrWhiteSpace(request.PostingKey)
            ? $"manual_accrual:{accrualId:N}:accrued"
            : request.PostingKey.Trim();

        var draft = new LedgerEntryDraft(
            ProjectId: request.ProjectId,
            WorkPackageId: request.WorkPackageId,
            CostCodeId: request.CostCodeId,
            CostCategory: null,
            Measure: CostMeasure.Accrued,
            Kind: EntryKind.ManualAccrual,
            Amount: request.Amount,
            Currency: request.Currency,
            FxRate: request.FxRate,
            VatAmountBase: 0m,
            PostingDate: request.PostingDate,
            SourceType: "manual_accrual",
            SourceId: accrualId,
            SourceLineId: null,
            SourceVersion: 1,
            PostingKey: postingKey,
            Reason: request.Reason.Trim());

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await writer.PostAsync([draft], cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(result);
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<PostingResult>(Error.Validation(violation.Code, violation.Code));
        }
    }

    public async Task<Result<ReclassifyEntryResult>> ReclassifyEntryAsync(
        Guid entryId,
        ReclassifyEntryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<ReclassifyEntryResult>(Error.Validation(
                CostErrorCodes.ReclassifyReasonRequired, "cost.error.reclassify_reason_required"));
        }

        var original = await db.Entries
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == entryId, cancellationToken)
            .ConfigureAwait(false);

        if (original is null)
        {
            return Result.Failure<ReclassifyEntryResult>(Error.NotFound(
                CostErrorCodes.LedgerEntryNotFound, "cost.error.ledger_entry_not_found"));
        }

        if (original.Kind == EntryKind.Reversal)
        {
            return Result.Failure<ReclassifyEntryResult>(Error.Validation(
                CostErrorCodes.CannotReclassifyReversal, "cost.error.cannot_reclassify_reversal"));
        }

        var opKey = Guid.NewGuid().ToString("N");
        var reason = request.Reason.Trim();

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var reversal = await writer.ReverseAsync(
                entryId,
                reason,
                $"reclass-rev:{entryId:N}:{opKey}",
                cancellationToken).ConfigureAwait(false);

            var reclassDraft = new LedgerEntryDraft(
                ProjectId: original.ProjectId,
                WorkPackageId: request.TargetWorkPackageId,
                CostCodeId: request.TargetCostCodeId,
                CostCategory: original.CostCategory,
                Measure: original.Measure,
                Kind: EntryKind.Reclass,
                Amount: original.Amount,
                Currency: original.Currency,
                FxRate: original.FxRate,
                VatAmountBase: original.VatAmountBase,
                PostingDate: original.PostingDate,
                SourceType: original.SourceType,
                SourceId: original.SourceId,
                SourceLineId: original.SourceLineId,
                SourceVersion: original.SourceVersion,
                PostingKey: $"reclass-new:{entryId:N}:{opKey}",
                GroupId: original.GroupId,
                Reason: reason);

            var repost = await writer.PostAsync([reclassDraft], cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

            return Result.Success(new ReclassifyEntryResult(reversal, repost.EntryIds));
        }
        catch (DomainRuleViolation violation)
        {
            var error = violation.Code == "cost.entry_already_reversed"
                ? Error.Conflict(violation.Code, violation.Code)
                : Error.Validation(violation.Code, violation.Code);
            return Result.Failure<ReclassifyEntryResult>(error);
        }
    }
}
