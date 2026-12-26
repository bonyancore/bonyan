using Construction.Cash.Contracts;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Approvals;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Application;

/// <summary>CSH-207 application service for receivable overrides, follow-ups and write-offs.</summary>
public sealed class ReceivableDeltaService(
    CashDbContext db,
    TimeProvider? timeProvider = null,
    IApprovalService? approvals = null) : IReceivableDeltaService
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;

    public async Task<ReceivableDateOverride> OverrideExpectedDateAsync(
        Guid tenantId,
        Guid receivableId,
        DateOnly newExpectedDate,
        string reason,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var receivable = await GetReceivableAsync(tenantId, receivableId, cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();
        var oldExpectedDate = receivable.OverrideExpectedDate(newExpectedDate, actorId, now);
        var entry = ReceivableDateOverride.Create(
            tenantId, receivable.ProjectId, receivable.Id, oldExpectedDate, newExpectedDate,
            reason, actorId, now);
        db.ReceivableDateOverrides.Add(entry);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return entry;
    }

    public async Task<IReadOnlyList<ReceivableDateOverride>> ListDateOverridesAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken cancellationToken = default) =>
        await db.ReceivableDateOverrides
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.ReceivableId == receivableId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<ReceivableFollowUp> CreateFollowUpAsync(
        Guid tenantId,
        Guid receivableId,
        string? status,
        string? notes,
        DateOnly? nextFollowUpDate,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var receivable = await GetReceivableAsync(tenantId, receivableId, cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();
        var followUp = ReceivableFollowUp.Create(
            tenantId, receivable.ProjectId, receivableId, status, notes, nextFollowUpDate, actorId, now);
        db.ReceivableFollowUps.Add(followUp);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return followUp;
    }

    public async Task<IReadOnlyList<ReceivableFollowUp>> ListFollowUpsAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken cancellationToken = default) =>
        await db.ReceivableFollowUps
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.ReceivableId == receivableId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<ReceivableFollowUp?> GetFollowUpAsync(
        Guid tenantId,
        Guid receivableId,
        Guid followUpId,
        CancellationToken cancellationToken = default) =>
        db.ReceivableFollowUps.FirstOrDefaultAsync(
            x => x.TenantId == tenantId && x.ReceivableId == receivableId && x.Id == followUpId,
            cancellationToken);

    public async Task<ReceivableFollowUp> UpdateFollowUpAsync(
        Guid tenantId,
        Guid receivableId,
        Guid followUpId,
        string? status,
        string? notes,
        DateOnly? nextFollowUpDate,
        bool clearNextFollowUpDate,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var followUp = await GetFollowUpAsync(tenantId, receivableId, followUpId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainRuleViolation(
                CashErrorCodes.ReceivableFollowUpNotFound,
                CashErrorCodes.English(CashErrorCodes.ReceivableFollowUpNotFound));
        followUp.Update(status, notes, nextFollowUpDate, clearNextFollowUpDate, actorId, _clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return followUp;
    }

    public async Task DeleteFollowUpAsync(
        Guid tenantId,
        Guid receivableId,
        Guid followUpId,
        CancellationToken cancellationToken = default)
    {
        var followUp = await GetFollowUpAsync(tenantId, receivableId, followUpId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainRuleViolation(
                CashErrorCodes.ReceivableFollowUpNotFound,
                CashErrorCodes.English(CashErrorCodes.ReceivableFollowUpNotFound));
        db.ReceivableFollowUps.Remove(followUp);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ReceivableWriteOff>> CreateWriteOffRequestAsync(
        Guid tenantId,
        Guid receivableId,
        decimal? amountBase,
        string reason,
        string? context,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (approvals is null)
        {
            return Result.Failure<ReceivableWriteOff>(Error.Failure(
                CashErrorCodes.ReceivableWriteOffApprovalUnavailable,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffApprovalUnavailable)));
        }

        var receivable = await db.Receivables
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == receivableId, cancellationToken)
            .ConfigureAwait(false);
        if (receivable is null)
        {
            return Result.Failure<ReceivableWriteOff>(Error.NotFound(
                CashErrorCodes.ReceivableNotFound,
                CashErrorCodes.English(CashErrorCodes.ReceivableNotFound)));
        }

        if (receivable.WrittenOff)
        {
            return Result.Failure<ReceivableWriteOff>(Error.Conflict(
                CashErrorCodes.ReceivableAlreadyWrittenOff,
                CashErrorCodes.English(CashErrorCodes.ReceivableAlreadyWrittenOff)));
        }

        var outstanding = receivable.AmountBase - (receivable.ReceivedAmountBase ?? 0m);
        var amount = amountBase ?? outstanding;
        if (amount <= 0m)
        {
            return Result.Failure<ReceivableWriteOff>(Error.Validation(
                CashErrorCodes.ReceivableWriteOffInvalidAmount,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffInvalidAmount)));
        }

        if (amount > outstanding)
        {
            return Result.Failure<ReceivableWriteOff>(Error.Validation(
                CashErrorCodes.ReceivableWriteOffExceedsOutstanding,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffExceedsOutstanding)));
        }

        ReceivableWriteOff writeOff;
        try
        {
            writeOff = ReceivableWriteOff.Create(
                tenantId, receivable.ProjectId, receivable.Id, amount, receivable.Currency,
                reason, actorId, _clock.GetUtcNow());
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ReceivableWriteOff>(Error.Validation(ex.Code, ex.Message));
        }

        db.ReceivableWriteOffs.Add(writeOff);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var request = new CreateApprovalRequestRequest(
            CashApprovalRecordTypes.WriteOff,
            writeOff.Id,
            receivable.ProjectId,
            writeOff.AmountBase,
            writeOff.Currency,
            Trade: null,
            Context: context,
            RecordVersion: null,
            RecordNumber: $"WO-{writeOff.Id:N}"[..15]);

        var approval = await approvals.RequestAsync(request, actorId, cancellationToken).ConfigureAwait(false);
        if (approval.IsFailure)
        {
            db.ReceivableWriteOffs.Remove(writeOff);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ReceivableWriteOff>(Error.Failure(
                CashErrorCodes.ReceivableWriteOffApprovalFailed,
                approval.Error.Message));
        }

        writeOff.SetApprovalInstance(approval.Value.Id);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(writeOff);
    }

    public async Task<IReadOnlyList<ReceivableWriteOff>> ListWriteOffsAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken cancellationToken = default) =>
        await db.ReceivableWriteOffs
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.ReceivableId == receivableId)
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<ReceivableWriteOff?> GetWriteOffAsync(
        Guid tenantId,
        Guid writeOffId,
        CancellationToken cancellationToken = default) =>
        db.ReceivableWriteOffs.FirstOrDefaultAsync(
            x => x.TenantId == tenantId && x.Id == writeOffId, cancellationToken);

    public async Task<ReceivableWriteOff> ExecuteWriteOffAsync(
        Guid tenantId,
        Guid writeOffId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var writeOff = await GetWriteOffAsync(tenantId, writeOffId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainRuleViolation(
                CashErrorCodes.ReceivableWriteOffNotFound,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffNotFound));

        if (writeOff.Status == ReceivableWriteOffStatuses.Executed)
        {
            return writeOff;
        }

        if (writeOff.Status != ReceivableWriteOffStatuses.Approved)
        {
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableWriteOffNotApproved,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffNotApproved));
        }

        var receivable = await GetReceivableAsync(tenantId, writeOff.ReceivableId, cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();
        receivable.ApplyWriteOff(
            DateOnly.FromDateTime(now.UtcDateTime), writeOff.AmountBase, writeOff.Reason, actorId, now);
        writeOff.MarkExecuted(actorId, now);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return writeOff;
    }

    private async Task<Receivable> GetReceivableAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken cancellationToken) =>
        await db.Receivables
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == receivableId, cancellationToken)
            .ConfigureAwait(false)
        ?? throw new DomainRuleViolation(
            CashErrorCodes.ReceivableNotFound,
            CashErrorCodes.English(CashErrorCodes.ReceivableNotFound));
}
