using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

/// <summary>
/// 107-C merge (plan §"State Machine: Merge"): select -> check -> execute -> re-point -> log -> undo grace.
/// The row of <c>from</c> stays (status = merged, merged_into_id = to) and <c>core.merge_log</c> acts as the redirect table.
/// </summary>
internal sealed class PartyMergeService(
    CoreDbContext db,
    ITenantContext tenant,
    TimeSpan undoGrace,
    IOutbox outbox) : IPartyMergeService
{
    public async Task<Result<MergeLogSummary>> MergeAsync(
        Guid fromPartyId, Guid actorId, MergePartyRequest request, DateTimeOffset now, CancellationToken ct = default)
    {
        if (actorId == Guid.Empty) return Fail(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant)
            return Result.Failure<MergeLogSummary>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (request.KeepPartyId == fromPartyId) return Fail("core.party_merge_self", "A party cannot be merged into itself.");
        if (string.IsNullOrWhiteSpace(request.Reason)) return Fail("core.party_block_reason_required", "A reason is required.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var from = await db.Parties.SingleOrDefaultAsync(x => x.Id == fromPartyId, ct).ConfigureAwait(false);
            var to = await db.Parties.SingleOrDefaultAsync(x => x.Id == request.KeepPartyId, ct).ConfigureAwait(false);
            if (from is null || to is null)
                return Result.Failure<MergeLogSummary>(Error.NotFound(CoreErrorCodes.PartyNotFound, "Party not found."));

            // State machine: only active / inactive parties can be merged; the survivor must be active.
            if (from.Status == PartyStatus.Merged) return Fail("core.party_already_merged", "The party is already merged.");
            if (from.Status is not (PartyStatus.Active or PartyStatus.Inactive))
                return Fail("core.party_invalid_transition", "Only an active or inactive party can be merged.");
            if (to.Status != PartyStatus.Active)
                return Fail("core.party_merge_target_invalid", "The party to keep must be active.");

            if (from.PartyKind != to.PartyKind)
                return Fail("core.party_merge_kind_mismatch", "Only parties of the same kind can be merged.");

            from.MarkAsMerged(to.Id);

            // Re-point the references that exist today: Project.ClientPartyId. Other modules (Procurement,
            // Contracts) resolve from_id through merge_log; their own FKs are re-pointed by them.
            var projects = await db.Projects.Where(p => p.ClientPartyId == fromPartyId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ClientPartyId, to.Id), ct).ConfigureAwait(false);

            var pair = await db.PartyDuplicateCandidates
                .Where(c => c.Status == DuplicateCandidateStatus.Open &&
                            ((c.PartyAId == from.Id && c.PartyBId == to.Id) || (c.PartyAId == to.Id && c.PartyBId == from.Id)))
                .ToListAsync(ct).ConfigureAwait(false);
            foreach (var c in pair) c.MarkMerged(actorId, now);

            var counts = JsonSerializer.Serialize(new Dictionary<string, int> { ["core.projects.client_party_id"] = projects });
            var log = MergeLog.Create(Guid.CreateVersion7(), tenant.Current.Value, "party", from.Id, to.Id,
                actorId, now, request.Reason, counts, now + undoGrace);
            db.MergeLogs.Add(log);
            await outbox.PublishAsync(new PartyMergedV1(from.Id, to.Id, log.Id), actorId: actorId, cancellationToken: ct)
                .ConfigureAwait(false);

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(log));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail(ex.Code, ex.Message);
        }
    }

    public async Task<Result<IReadOnlyList<MergeLogSummary>>> ListLogAsync(CancellationToken ct = default)
    {
        var rows = await db.MergeLogs.AsNoTracking().OrderByDescending(x => x.MergedAt).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MergeLogSummary>>(rows.Select(ToSummary).ToList());
    }

    private static MergeLogSummary ToSummary(MergeLog l) =>
        new(l.Id, l.EntityType, l.FromId, l.ToId, l.MergedBy, l.MergedAt, l.Reason, l.RepointedCounts, l.UndoUntil);

    private static Result<MergeLogSummary> Fail(string code, string message)
        => Result.Failure<MergeLogSummary>(Error.Validation(code, message));
}
