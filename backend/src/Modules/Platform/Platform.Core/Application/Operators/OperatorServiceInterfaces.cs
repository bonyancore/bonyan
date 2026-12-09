using Construction.Kernel;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Entitlements;

namespace Construction.Platform.Core.Application.Operators;

public interface IOperatorAuthService
{
    Task<Result<OperatorMfaEnrollResponse>> EnrollMfaAsync(
        OperatorMfaEnrollRequest request,
        CancellationToken cancellationToken = default);

    Task<Result> ActivateMfaAsync(
        OperatorMfaActivateRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<OperatorLoginResponse>> LoginAsync(
        OperatorLoginRequest request,
        CancellationToken cancellationToken = default);
}

public interface IOperatorTenantService
{
    Task<Result<CreateTenantResponse>> CreateTenantAsync(
        CreateTenantRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default);

    Task<Result<CreateTenantResponse>> RetryProvisioningAsync(
        Guid tenantId,
        Guid operatorId,
        RetryProvisioningRequest? request = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TenantSummaryDto>> ListTenantsAsync(CancellationToken cancellationToken = default);

    Task<Result<TenantDetailDto>> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken = default);
}

public interface IOperatorCatalogService
{
    Task<OperatorCatalogDto> GetCatalogAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PlanDto>> ListOperatorPlansAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PublicPlanDto>> ListPublicPlansAsync(CancellationToken cancellationToken = default);

    Task<Result<PlanDto>> CreatePlanAsync(
        CreatePlanRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default);

    Task<Result<PlanDto>> UpdatePlanAsync(
        string planCode,
        UpdatePlanRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default);
}

public interface IOperatorPlanAndEntitlementService
{
    Task<Result<EntitlementMutationResult>> GrantEntitlementAsync(
        Guid tenantId,
        GrantTenantEntitlementRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default);

    Task<Result<EntitlementMutationResult>> ChangeModuleSubPlanAsync(
        Guid tenantId,
        string moduleCode,
        ChangeModuleSubPlanRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default);

    Task<Result<ChangeTenantPlanResponse>> ChangeTenantPlanAsync(
        Guid tenantId,
        ChangeTenantPlanRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default);

    Task<Result<ChangeTenantPlanResponse>> ConfirmPlanDowngradeAsync(
        Guid tenantId,
        ConfirmPlanDowngradeRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default);
}
