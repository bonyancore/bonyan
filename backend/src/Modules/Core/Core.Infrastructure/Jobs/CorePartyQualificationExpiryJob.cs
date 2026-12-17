using Construction.Core.Contracts;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Jobs;

/// <summary>
/// Spec 02 §9 (<c>core_party_qualification_expiry</c>): runs daily at 06:00 in the tenant's timezone.
/// Marks expired party-role qualifications as <c>expired</c>, publishes <c>core.party.updated.v1</c>,
/// and notifies <c>COR_QUALIFICATION_EXPIRING</c> 30 days before expiry.
/// </summary>
public sealed class CorePartyQualificationExpiryJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string Name = "core_party_qualification_expiry";
    public const string TemplateExpiring = "COR_QUALIFICATION_EXPIRING";
    private const int WarningWindowDays = 30;

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => ModuleInfo.Code;

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "0 6 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<CorePartyQualificationExpiryJob>>();

        var today = CoreJobSupport.TenantToday(context.Clock.UtcNow, context.TimeZoneId);
        var warningCutoff = today.AddDays(WarningWindowDays);

        var parties = await db.Parties
            .Include(p => p.Roles)
            .Where(p => p.Status != PartyStatus.Merged && p.Roles.Any(r =>
                (r.QualificationStatus == QualificationStatus.Approved ||
                 r.QualificationStatus == QualificationStatus.Conditional) &&
                r.QualifiedUntil != null &&
                r.QualifiedUntil <= warningCutoff))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (parties.Count == 0)
        {
            return;
        }

        var outbox = new EfOutboxWriter(db, tenantContext, context.Clock);
        var expiredCount = 0;
        var expiringNotices = new List<(Party Party, DateOnly Until)>();

        foreach (var party in parties)
        {
            var expiredAny = false;
            DateOnly? soonestExpiring = null;

            foreach (var role in party.Roles)
            {
                if ((role.QualificationStatus != QualificationStatus.Approved &&
                     role.QualificationStatus != QualificationStatus.Conditional) ||
                    role.QualifiedUntil is null)
                {
                    continue;
                }

                var until = role.QualifiedUntil.Value;
                if (until < today)
                {
                    role.SetQualification(QualificationStatus.Expired, until, role.QualifiedAt, role.QualifiedBy);
                    expiredAny = true;
                }
                else if (until <= warningCutoff && (soonestExpiring is null || until < soonestExpiring.Value))
                {
                    soonestExpiring = until;
                }
            }

            if (expiredAny)
            {
                expiredCount++;
                outbox.Publish(new PartyUpdatedV1(
                    party.Id,
                    party.PartyNo,
                    party.Status.ToDbValue(),
                    ChangedFields: ["qualification_status"],
                    Roles: party.Roles.Select(r => r.Role.ToDbValue()).ToArray(),
                    QualificationStatuses: party.Roles.Select(r => r.QualificationStatus.ToDbValue()).ToArray()));
            }

            if (soonestExpiring is not null)
            {
                expiringNotices.Add((party, soonestExpiring.Value));
            }
        }

        if (expiredCount > 0)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var (party, until) in expiringNotices)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var partyName = party.NameAr ?? party.NameEn ?? party.PartyNo;
            var dateText = until.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

            await CoreJobSupport.NotifyPermissionHoldersAsync(
                _scopeFactory,
                scope.ServiceProvider,
                context.TenantId,
                CorePermissions.PartyManage,
                TemplateExpiring,
                $"{party.Id:N}:{dateText}",
                $"/core/parties/{party.Id}",
                "party",
                party.Id,
                new Dictionary<string, object?>
                {
                    ["party"] = partyName,
                    ["date"] = dateText
                },
                logger,
                cancellationToken).ConfigureAwait(false);
        }
    }
}
