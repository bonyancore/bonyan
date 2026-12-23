using Construction.Modules;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Construction.Reporting.Core.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Reporting.Api;

public static class PortfolioEndpoints
{
    public static IEndpointRouteBuilder MapPortfolioEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/company")
            .WithTags("Portfolio")
            .WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.EntitlementCode));

        group.MapGet("/portfolio", async (
                HttpContext http,
                IAuthorizationService authorization,
                ICompanyPortfolioQuery query,
                string? period,
                DateOnly? from,
                DateOnly? to,
                string? projectStatus,
                string? search,
                int? page,
                int? pageSize,
                string? sortBy,
                string? sortDirection,
                CancellationToken ct) =>
            {
                var includeCost = await DashboardEndpoints.SeesCostAsync(http, authorization).ConfigureAwait(false);
                var request = new CompanyPortfolioRequest(
                    period, from, to, projectStatus, search, page, pageSize, sortBy, sortDirection, includeCost);
                var result = await query.GetAsync(request, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : DashboardEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.PortfolioView)
            .Produces<CompanyPortfolioDto>()
            .WithName("GetCompanyPortfolio")
            .WithSummary("Company portfolio overview");

        return app;
    }
}