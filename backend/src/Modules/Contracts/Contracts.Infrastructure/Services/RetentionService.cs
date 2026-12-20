using System.Text.Json;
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
using Npgsql;

namespace Construction.Contracts.Infrastructure.Services;

public sealed class RetentionService(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IProjectVisibilityService projectVisibility,
    IContractsPlatformGateway platformGateway,
    TimeProvider timeProvider,
    Construction.Contracts.Contracts.IRetentionReleaseReceivableQuery retentionReceivables) : IRetentionService
{
    public async Task<Result<RetentionSummaryDto>> GetSummaryAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<RetentionSummaryDto>(TenantRequiredError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<RetentionSummaryDto>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<RetentionSummaryDto>(ProjectAccessDeniedError());
        }

        var version = GetEffectiveVersion(contract);
        var rules = version?.RetentionReleaseRules.OrderBy(r => r.Stage).ToList() ?? [];

        var ledgerEntries = await db.RetentionLedgerEntries
            .AsNoTracking()
            .Where(e => e.ContractId == contractId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var totals = RetentionCalculator.ComputeLedgerTotals(ledgerEntries);

        var releases = await db.RetentionReleases
            .AsNoTracking()
            .Where(r => r.ContractId == contractId)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var receivableByRelease = await LoadReceivablesAsync(
            tenantContext.Current.Value,
            releases.Select(r => r.Id).ToList(),
            ct).ConfigureAwait(false);

        var facts = await db.CloseoutGateFacts
            .AsNoTracking()
            .Where(f => f.ProjectId == contract.ProjectId)
            .ToDictionaryAsync(f => f.HandoverType, ct)
            .ConfigureAwait(false);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var roundingScale = version?.CertificateRoundingScale ?? 0;

        var stageDtos = new List<RetentionStageSummaryDto>(rules.Count);
        foreach (var rule in rules)
        {
            var stageReleases = releases.Where(r => r.Stage == rule.Stage).ToList();
            var alreadyReleased = stageReleases
                .Where(r => r.Status is RetentionReleaseStatus.Approved
                    or RetentionReleaseStatus.Invoiced
                    or RetentionReleaseStatus.Collected)
                .Sum(r => r.ApprovedAmount ?? 0m);

            var active = stageReleases.FirstOrDefault(r => r.Status is RetentionReleaseStatus.Requested
                or RetentionReleaseStatus.Approved
                or RetentionReleaseStatus.Invoiced
                or RetentionReleaseStatus.Collected);

            var gate = RetentionCalculator.EvaluateGate(rule, facts, today);
            var releasable = RetentionCalculator.ComputeStageReleasable(
                totals.TotalHeld,
                rule.ReleasePctOfHeld,
                alreadyReleased,
                totals.CurrentBalance,
                roundingScale);

            stageDtos.Add(new RetentionStageSummaryDto(
                rule.Stage.ToDbString(),
                includeAmounts ? rule.ReleasePctOfHeld : null,
                includeAmounts ? alreadyReleased : null,
                includeAmounts ? releasable : null,
                gate.GateMet,
                gate.OpenCriticalPunch,
                rule.RequiresNoOpenCriticalPunch,
                rule.DlpMonthsAfter,
                gate.HandoverCompletedOn,
                gate.DlpEligibleOn,
                active?.Id,
                active?.Status.ToDbString()));
        }

        var ledgerDtos = ledgerEntries
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.EntryDate)
            .Select(e => e.ToDto(includeAmounts))
            .ToArray();

        return Result.Success(new RetentionSummaryDto(
            contract.Id,
            contract.ProjectId,
            contract.Currency,
            includeAmounts ? totals.TotalHeld : null,
            includeAmounts ? totals.TotalReleased : null,
            includeAmounts ? totals.CurrentBalance : null,
            stageDtos,
            releases
                .Select(r => r.ToDto(
                    includeAmounts,
                    receivableByRelease.TryGetValue(r.Id, out var info) ? info : null))
                .ToArray(),
            ledgerDtos));
    }

    public async Task<Result<IReadOnlyList<RetentionLedgerEntryDto>>> GetLedgerAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<RetentionLedgerEntryDto>>(TenantRequiredError());
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Where(c => c.Id == contractId)
            .Select(c => new { c.Id, c.ProjectId })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<IReadOnlyList<RetentionLedgerEntryDto>>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<IReadOnlyList<RetentionLedgerEntryDto>>(ProjectAccessDeniedError());
        }

        var entries = await db.RetentionLedgerEntries
            .AsNoTracking()
            .Where(e => e.ContractId == contractId)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.EntryDate)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        IReadOnlyList<RetentionLedgerEntryDto> ledger =
            [.. entries.Select(e => e.ToDto(includeAmounts))];
        return Result.Success(ledger);
    }

    private async Task<IReadOnlyDictionary<Guid, Construction.Contracts.Contracts.RetentionReleaseReceivableInfo>> LoadReceivablesAsync(
        Guid tenantId,
        List<Guid> releaseIds,
        CancellationToken ct)
    {
        if (releaseIds.Count == 0)
        {
            return new Dictionary<Guid, Construction.Contracts.Contracts.RetentionReleaseReceivableInfo>();
        }

        return await retentionReceivables
            .GetByReleaseIdsAsync(tenantId, releaseIds, ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<RetentionReleaseDto>> RequestReleaseAsync(
        Guid contractId,
        Guid actorId,
        RequestRetentionReleaseRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<RetentionReleaseDto>(TenantRequiredError());
        }

        if (!ContractEnumExtensions.TryParseRetentionReleaseStage(request.Stage, out var stage))
        {
            return Result.Failure<RetentionReleaseDto>(Error.Validation(
                ContractsErrorCodes.RetentionRuleInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.RetentionRuleInvalid)));
        }

        var isRelational = db.Database.IsRelational();
        await using var tx = isRelational
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;

        if (isRelational)
        {
            await AcquireContractLockAsync(contractId, ct).ConfigureAwait(false);
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<RetentionReleaseDto>(ContractNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<RetentionReleaseDto>(ProjectAccessDeniedError());
        }

        var version = GetEffectiveVersion(contract);
        var rule = version?.RetentionReleaseRules.FirstOrDefault(r => r.Stage == stage);
        if (rule is null)
        {
            return Result.Failure<RetentionReleaseDto>(Error.Validation(
                ContractsErrorCodes.ReleaseGateNotMet,
                $"No retention release rule is configured for stage '{stage.ToDbString()}'."));
        }

        var hasActiveOrCompleted = await db.RetentionReleases
            .AsNoTracking()
            .AnyAsync(
                r => r.ContractId == contractId
                     && r.Stage == stage
                     && (r.Status == RetentionReleaseStatus.Requested
                         || r.Status == RetentionReleaseStatus.Approved
                         || r.Status == RetentionReleaseStatus.Invoiced
                         || r.Status == RetentionReleaseStatus.Collected),
                ct)
            .ConfigureAwait(false);

        if (hasActiveOrCompleted)
        {
            return Result.Failure<RetentionReleaseDto>(Error.Conflict(
                ContractsErrorCodes.ReleaseStageTaken,
                ContractsErrorCodes.English(ContractsErrorCodes.ReleaseStageTaken)));
        }

        var facts = await db.CloseoutGateFacts
            .AsNoTracking()
            .Where(f => f.ProjectId == contract.ProjectId)
            .ToDictionaryAsync(f => f.HandoverType, ct)
            .ConfigureAwait(false);

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var gate = RetentionCalculator.EvaluateGate(rule, facts, today);
        if (!gate.GateMet)
        {
            return Result.Failure<RetentionReleaseDto>(Error.Validation(
                ContractsErrorCodes.ReleaseGateNotMet,
                gate.MissingReason ?? ContractsErrorCodes.English(ContractsErrorCodes.ReleaseGateNotMet)));
        }

        var ledgerEntries = await db.RetentionLedgerEntries
            .AsNoTracking()
            .Where(e => e.ContractId == contractId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var totals = RetentionCalculator.ComputeLedgerTotals(ledgerEntries);
        var roundingScale = version?.CertificateRoundingScale ?? 0;
        var releasable = RetentionCalculator.ComputeStageReleasable(
            totals.TotalHeld,
            rule.ReleasePctOfHeld,
            alreadyReleasedForStage: 0m,
            totals.CurrentBalance,
            roundingScale);

        if (request.RequestedAmount <= 0m || request.RequestedAmount > releasable || request.RequestedAmount > totals.CurrentBalance)
        {
            return Result.Failure<RetentionReleaseDto>(Error.Validation(
                ContractsErrorCodes.ReleaseExceedsBalance,
                ContractsErrorCodes.English(ContractsErrorCodes.ReleaseExceedsBalance)));
        }

        var releaseId = Guid.NewGuid();
        var dbConn = isRelational ? db.Database.GetDbConnection() : null!;
        var dbTx = isRelational ? tx!.GetDbTransaction() : null!;

        var releaseNumber = isRelational
            ? await platformGateway.AllocateDocumentNumberAsync(
                dbConn,
                dbTx,
                ContractsNumberSeriesCodes.RetentionRelease,
                ContractsApprovalRecordTypes.RetentionRelease,
                releaseId,
                contract.ProjectId,
                ct).ConfigureAwait(false)
            : $"RRL-{releaseId.ToString("N")[..6].ToUpperInvariant()}";

        var gateSnapshotJson = JsonSerializer.Serialize(new
        {
            stage = stage.ToDbString(),
            handoverPackageId = gate.HandoverPackageId,
            handoverCompletedOn = gate.HandoverCompletedOn,
            dlpEligibleOn = gate.DlpEligibleOn,
            openCriticalPunchCount = gate.OpenCriticalPunch,
            requiresNoOpenCriticalPunch = rule.RequiresNoOpenCriticalPunch,
            totalHeld = totals.TotalHeld,
            currentBalance = totals.CurrentBalance,
            releasableAmount = releasable,
            evaluatedAt = now
        });

        var expectedReceiptDate = today.AddDays(version?.PaymentTermsDays ?? 30);
        var releaseRes = RetentionRelease.CreateRequest(
            tenantContext.Current,
            contractId,
            contract.ProjectId,
            releaseNumber,
            stage,
            request.RequestedAmount,
            gateSnapshotJson,
            expectedReceiptDate,
            request.Note,
            actorId,
            now,
            releaseId);

        if (releaseRes.IsFailure)
        {
            return Result.Failure<RetentionReleaseDto>(releaseRes.Error);
        }

        var release = releaseRes.Value;
        var approval = await platformGateway.RequestApprovalAsync(
            dbConn,
            dbTx,
            ContractsApprovalRecordTypes.RetentionRelease,
            actorId,
            release.Id,
            contract.ProjectId,
            release.RequestedAmount,
            contract.Currency,
            release.ReleaseNumber,
            ct).ConfigureAwait(false);

        if (approval.IsFailure)
        {
            return Result.Failure<RetentionReleaseDto>(approval.Error);
        }

        release.AttachApprovalInstance(approval.Value);
        db.RetentionReleases.Add(release);

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (tx is not null)
        {
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(release.ToDto(includeAmounts));
    }

    public async Task<Result<RetentionReleaseDto>> ApproveAsync(
        Guid releaseId,
        Guid actorId,
        ApproveRetentionReleaseRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<RetentionReleaseDto>(TenantRequiredError());
        }

        var isRelational = db.Database.IsRelational();
        await using var tx = isRelational
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;

        var release = await db.RetentionReleases
            .FirstOrDefaultAsync(r => r.Id == releaseId, ct)
            .ConfigureAwait(false);

        if (release is null)
        {
            return Result.Failure<RetentionReleaseDto>(ReleaseNotFoundError());
        }

        if (isRelational)
        {
            await AcquireContractLockAsync(release.ContractId, ct).ConfigureAwait(false);
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(release.ProjectId))
        {
            return Result.Failure<RetentionReleaseDto>(ProjectAccessDeniedError());
        }

        if (release.ApprovalInstanceId is { } approvalInstanceId)
        {
            var instance = await platformGateway.GetApprovalAsync(approvalInstanceId, ct).ConfigureAwait(false);
            if (instance is not null && string.Equals(instance.Status, "pending", StringComparison.OrdinalIgnoreCase))
            {
                var decide = await platformGateway.DecideApprovalAsync(
                    approvalInstanceId,
                    approve: true,
                    request.Reason,
                    instance.RowVersion,
                    actorId,
                    ct).ConfigureAwait(false);

                if (decide.IsFailure)
                {
                    return Result.Failure<RetentionReleaseDto>(decide.Error);
                }
            }
        }

        var ledgerEntries = await db.RetentionLedgerEntries
            .AsNoTracking()
            .Where(e => e.ContractId == release.ContractId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var totals = RetentionCalculator.ComputeLedgerTotals(ledgerEntries);
        var now = timeProvider.GetUtcNow();

        var approveRes = release.Approve(
            request.ApprovedAmount,
            request.Reason,
            totals.CurrentBalance,
            actorId,
            now);

        if (approveRes.IsFailure)
        {
            return Result.Failure<RetentionReleaseDto>(approveRes.Error);
        }

        var ledgerRes = RetentionLedgerEntry.CreateReleased(
            tenantContext.Current,
            release.ContractId,
            release.Id,
            release.ApprovedAmount!.Value,
            totals.CurrentBalance,
            DateOnly.FromDateTime(now.UtcDateTime),
            actorId,
            now);

        if (ledgerRes.IsFailure)
        {
            return Result.Failure<RetentionReleaseDto>(ledgerRes.Error);
        }

        var currency = await db.Contracts
            .AsNoTracking()
            .Where(c => c.Id == release.ContractId)
            .Select(c => c.Currency)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(currency))
        {
            return Result.Failure<RetentionReleaseDto>(ContractNotFoundError());
        }

        db.RetentionLedgerEntries.Add(ledgerRes.Value);
        var outbox = new EfOutboxWriter(db, tenantContext);
        outbox.Publish(
            new RetentionReleasedV1(
                release.Id,
                release.ContractId,
                release.ProjectId,
                release.Stage.ToDbString(),
                release.ApprovedAmount.Value,
                release.ExpectedReceiptDate,
                release.Status.ToDbString(),
                currency),
            projectId: release.ProjectId,
            actorId: actorId);

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (tx is not null)
        {
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }

        var receivableByRelease = await LoadReceivablesAsync(
            tenantContext.Current.Value,
            [release.Id],
            ct).ConfigureAwait(false);
        return Result.Success(release.ToDto(
            includeAmounts,
            receivableByRelease.TryGetValue(release.Id, out var info) ? info : null));
    }

    public async Task<Result<RetentionReleaseDto>> RejectAsync(
        Guid releaseId,
        Guid actorId,
        RetentionDecisionReasonRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<RetentionReleaseDto>(TenantRequiredError());
        }

        var release = await db.RetentionReleases
            .FirstOrDefaultAsync(r => r.Id == releaseId, ct)
            .ConfigureAwait(false);

        if (release is null)
        {
            return Result.Failure<RetentionReleaseDto>(ReleaseNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(release.ProjectId))
        {
            return Result.Failure<RetentionReleaseDto>(ProjectAccessDeniedError());
        }

        if (release.ApprovalInstanceId is { } approvalInstanceId)
        {
            var instance = await platformGateway.GetApprovalAsync(approvalInstanceId, ct).ConfigureAwait(false);
            if (instance is not null && string.Equals(instance.Status, "pending", StringComparison.OrdinalIgnoreCase))
            {
                var decide = await platformGateway.DecideApprovalAsync(
                    approvalInstanceId,
                    approve: false,
                    request.Reason,
                    instance.RowVersion,
                    actorId,
                    ct).ConfigureAwait(false);

                if (decide.IsFailure)
                {
                    return Result.Failure<RetentionReleaseDto>(decide.Error);
                }
            }
        }

        var res = release.Reject(request.Reason, actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<RetentionReleaseDto>(res.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(release.ToDto(includeAmounts));
    }

    public async Task<Result<RetentionReleaseDto>> CancelAsync(
        Guid releaseId,
        Guid actorId,
        RetentionDecisionReasonRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<RetentionReleaseDto>(TenantRequiredError());
        }

        var release = await db.RetentionReleases
            .FirstOrDefaultAsync(r => r.Id == releaseId, ct)
            .ConfigureAwait(false);

        if (release is null)
        {
            return Result.Failure<RetentionReleaseDto>(ReleaseNotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(release.ProjectId))
        {
            return Result.Failure<RetentionReleaseDto>(ProjectAccessDeniedError());
        }

        if (release.ApprovalInstanceId is { } approvalInstanceId)
        {
            var instance = await platformGateway.GetApprovalAsync(approvalInstanceId, ct).ConfigureAwait(false);
            if (instance is not null && string.Equals(instance.Status, "pending", StringComparison.OrdinalIgnoreCase))
            {
                var decide = await platformGateway.DecideApprovalAsync(
                    approvalInstanceId,
                    approve: false,
                    request.Reason,
                    instance.RowVersion,
                    actorId,
                    ct).ConfigureAwait(false);

                if (decide.IsFailure)
                {
                    return Result.Failure<RetentionReleaseDto>(decide.Error);
                }
            }
        }

        var res = release.Cancel(request.Reason, actorId, timeProvider.GetUtcNow());
        if (res.IsFailure)
        {
            return Result.Failure<RetentionReleaseDto>(res.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(release.ToDto(includeAmounts));
    }

    private async Task AcquireContractLockAsync(Guid contractId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM contracts.contracts WHERE id = @contractId FOR UPDATE",
            [new NpgsqlParameter("contractId", contractId)],
            ct).ConfigureAwait(false);
    }

    private static ContractVersion? GetEffectiveVersion(ClientContract contract) =>
        contract.Versions.FirstOrDefault(v => v.IsCurrent)
        ?? contract.Versions.OrderByDescending(v => v.Version).FirstOrDefault();

    private static Error TenantRequiredError() =>
        Error.Unauthorized("contracts.tenant_required", "Tenant context is required.");

    private static Error ContractNotFoundError() =>
        Error.NotFound(ContractsErrorCodes.ContractNotFound, ContractsErrorCodes.English(ContractsErrorCodes.ContractNotFound));

    private static Error ReleaseNotFoundError() =>
        Error.NotFound(ContractsErrorCodes.RetentionReleaseNotFound, ContractsErrorCodes.English(ContractsErrorCodes.RetentionReleaseNotFound));

    private static Error ProjectAccessDeniedError() =>
        Error.Forbidden(ContractsErrorCodes.ProjectAccessDenied, ContractsErrorCodes.English(ContractsErrorCodes.ProjectAccessDenied));
}
