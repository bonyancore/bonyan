using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Planning.Contracts;

namespace Construction.Planning.Infrastructure.Schedules;

internal sealed class PlanningCoreReferenceValidator(
    IWorkPackageDirectory workPackages,
    IZoneDirectory zones) : IPlanningCoreReferenceValidator
{
    public async Task<Result> ValidateActivityReferencesAsync(
        Guid projectId,
        Guid? workPackageId,
        Guid? zoneId,
        CancellationToken cancellationToken = default)
    {
        if (workPackageId is { } wpId &&
            !await workPackages.ExistsInProjectAsync(projectId, wpId, cancellationToken).ConfigureAwait(false))
        {
            return InvalidReference();
        }

        if (zoneId is { } zId &&
            !await zones.IsActiveAsync(projectId, zId, cancellationToken).ConfigureAwait(false))
        {
            return InvalidReference();
        }

        return Result.Success();
    }

    private static Result InvalidReference() => Result.Failure(Error.Validation(
        PlanningErrorCodes.ActivityReferenceInvalid,
        PlanningErrorCodes.English(PlanningErrorCodes.ActivityReferenceInvalid)));
}
