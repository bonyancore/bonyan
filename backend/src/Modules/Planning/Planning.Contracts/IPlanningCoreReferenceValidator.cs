using Construction.Kernel;

namespace Construction.Planning.Contracts;

/// <summary>Validates that referenced Core entities belong to the same tenant and project.</summary>
public interface IPlanningCoreReferenceValidator
{
    Task<Result> ValidateActivityReferencesAsync(
        Guid projectId,
        Guid? workPackageId,
        Guid? zoneId,
        CancellationToken cancellationToken = default);
}
