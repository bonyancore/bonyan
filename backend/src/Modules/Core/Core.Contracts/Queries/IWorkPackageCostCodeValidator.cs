namespace Construction.Core.Contracts.Queries;

/// <summary>
/// BR-COR-21: may a cost be booked on this project, work package and cost code?
/// </summary>
public interface IWorkPackageCostCodeValidator
{
    Task<WorkPackageValidation> ValidateAsync(
        Guid projectId, Guid workPackageId, Guid costCodeId, CancellationToken ct = default);
}

/// <summary>A valid result may still carry a warning in <c>ReasonCode</c>.</summary>
public sealed record WorkPackageValidation(bool Valid, string? ReasonCode = null);
