using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application.Ledger;
using Construction.Kernel;
using Construction.Modules;
using Construction.Web.Errors;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

/// <summary>
/// The ledger's read surface (CST-202). There is deliberately no write route: postings come from other
/// modules' events through <see cref="ILedgerWriter"/>, never from a browser, so POST/PUT/PATCH/DELETE
/// on <c>/ledger</c> do not exist at all.
/// </summary>
public static class LedgerEndpoints
{
    public static IEndpointRouteBuilder MapLedgerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cost/ledger")
            .WithTags("Cost Ledger")
            .WithMetadata(new ModuleCodeEndpointMetadata("cost"));

        group.MapGet("", async (
                ILedgerReader reader,
                Guid? projectId,
                Guid? workPackageId,
                Guid? costCodeId,
                string? measure,
                Guid? periodId,
                DateOnly? from,
                DateOnly? to,
                int? limit,
                string? cursor,
                CancellationToken cancellationToken) =>
            {
                CostMeasure? parsedMeasure = null;

                if (!string.IsNullOrWhiteSpace(measure))
                {
                    if (!CostMeasureNames.TryParse(measure, out var value))
                    {
                        return FromError(Error.Validation(
                            "cost.ledger_measure_invalid", "cost.error.ledger_measure_invalid"));
                    }

                    parsedMeasure = value;
                }

                try
                {
                    var page = await reader.ListAsync(
                        new LedgerQuery(
                            projectId,
                            workPackageId,
                            costCodeId,
                            parsedMeasure,
                            periodId,
                            from,
                            to,
                            limit ?? 50,
                            cursor),
                        cancellationToken).ConfigureAwait(false);

                    return Results.Ok(page);
                }
                catch (DomainRuleViolation violation)
                {
                    return FromError(Error.Validation(violation.Code, violation.Code));
                }
            })
            .RequireAuthorization(CostPermissions.LedgerView)
            .WithName("ListCostLedgerEntries")
            .WithSummary("List cost ledger entries")
            .WithDescription(
                "Filters by project, work package, cost code, measure, period and posting date; pages by " +
                "cursor with at most 200 rows. Requires cost.ledger.view.");

        group.MapGet("/summary", async (
                ILedgerReader reader,
                Guid projectId,
                Guid? periodId,
                CancellationToken cancellationToken) =>
            {
                if (projectId == Guid.Empty)
                {
                    return FromError(Error.Validation(
                        CostErrorCodes.LedgerProjectRequired, "cost.error.ledger_project_required"));
                }

                var summary = await reader.SummaryAsync(projectId, periodId, cancellationToken)
                    .ConfigureAwait(false);

                return Results.Ok(summary);
            })
            .RequireAuthorization(CostPermissions.LedgerView)
            .WithName("GetCostLedgerSummary")
            .WithSummary("Read the cost ledger totals per measure")
            .WithDescription(
                "Returns one row per measure (committed, accrued, invoiced, paid) and per category, plus " +
                "open commitment and accrued-not-paid. The measures are never summed together. " +
                "Requires cost.ledger.view.");

        group.MapGet("/unallocated", async (
                ILedgerReader reader,
                Guid projectId,
                Guid? periodId,
                CancellationToken cancellationToken) =>
            {
                if (projectId == Guid.Empty)
                {
                    return FromError(Error.Validation(
                        CostErrorCodes.LedgerProjectRequired, "cost.error.ledger_project_required"));
                }

                var unallocated = await reader.UnallocatedAsync(projectId, periodId, cancellationToken)
                    .ConfigureAwait(false);

                return Results.Ok(unallocated);
            })
            .RequireAuthorization(CostPermissions.LedgerView)
            .WithName("GetCostLedgerUnallocated")
            .WithSummary("List unallocated cost entries")
            .WithDescription(
                "Entries whose source line has no work package or no cost code (BR-CST-14). They are " +
                "inside the project totals and must be reclassified before they count per work package. " +
                "Requires cost.ledger.view.");

        group.MapPost("/manual-accruals", async (
                ICostLedgerOperationsService service,
                ManualAccrualRequest request,
                CancellationToken cancellationToken) =>
            {
                var result = await service.CreateManualAccrualAsync(request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodPrepare)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateManualAccrual")
            .WithSummary("Post a manual accrual entry")
            .WithDescription("Posts a manual accrual into the cost ledger with mandatory reason. Requires cost.period.prepare.");

        group.MapPost("/{id:guid}/reclassify", async (
                ICostLedgerOperationsService service,
                Guid id,
                ReclassifyEntryRequest request,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ReclassifyEntryAsync(id, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodPrepare)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("ReclassifyCostEntry")
            .WithSummary("Reclassify a cost ledger entry (BR-CST-15)")
            .WithDescription(
                "Reverses the existing cost entry and posts a new reclass entry with updated work package / " +
                "cost code in one transaction, preserving append-only ledger integrity. Requires cost.period.prepare.");

        return endpoints;
    }

    private static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
