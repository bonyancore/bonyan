using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Readiness;

/// <summary>Core's own activation checks: client, planned dates, at least one work package.</summary>
internal sealed class CoreReadinessProvider(CoreDbContext db) : IReadinessProvider
{
    public const string ClientSet = "core.client_set";
    public const string ValidDates = "core.valid_dates";
    public const string AtLeastOneWorkPackage = "core.at_least_one_wp";

    public string ProviderName => "core";

    public async Task<IReadOnlyList<ReadinessCheckDto>> EvaluateAsync(Guid projectId, CancellationToken ct = default)
    {
        var project = await db.Projects.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == projectId, ct)
            .ConfigureAwait(false);
        if (project is null)
        {
            return [];
        }

        var hasWorkPackage = await db.WorkPackages
            .AnyAsync(w => w.ProjectId == projectId && w.Status != WorkPackageStatus.Archived, ct)
            .ConfigureAwait(false);

        var datesValid = project.PlannedStartDate is { } start
                         && project.PlannedEndDate is { } end
                         && end >= start;

        return
        [
            Check(ClientSet, SetupSteps.Details, project.ClientPartyId is not null),
            Check(ValidDates, SetupSteps.Details, datesValid),
            Check(AtLeastOneWorkPackage, SetupSteps.Template, hasWorkPackage),
        ];
    }

    private static ReadinessCheckDto Check(string key, string step, bool passed) => new(
        key, step, ReadinessSeverities.Blocker,
        passed ? ReadinessResults.Pass : ReadinessResults.Fail,
        "readiness." + key);
}
