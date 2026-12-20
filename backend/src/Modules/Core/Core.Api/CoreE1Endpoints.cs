using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Kernel;
using Construction.Modules;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

internal static class CoreE1Endpoints
{
    public static void MapCoreE1Endpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core")
            .WithTags("Core Settings & Finance")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // Company settings
        group.MapGet("/company-settings", async (
            HttpResponse response,
            ICompanySettingsService service,
            CancellationToken ct) =>
        {
            var dto = await service.GetAsync(ct).ConfigureAwait(false);
            response.Headers.ETag = ETagHelper.ToETag(dto.RowVersion);
            return Results.Ok(dto);
        }).RequireAuthorization(CorePermissions.CompanyView);

        group.MapPatch("/company-settings", async (
            HttpResponse response,
            IIfMatchAccessor ifMatch,
            ICompanySettingsService service,
            UpdateCompanySettingsRequest request,
            CancellationToken ct) =>
        {
            if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var err))
            {
                return err!;
            }

            var result = await service.UpdateAsync(request, expectedRowVersion, ct).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                response.Headers.ETag = ETagHelper.ToETag(result.Value.RowVersion);
            }
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.CompanyManage);

        // Currencies
        group.MapGet("/currencies", async (
            ICompanySettingsService service,
            CancellationToken ct) =>
        {
            var items = await service.ListCurrenciesAsync(ct).ConfigureAwait(false);
            return Results.Ok(items);
        }).RequireAuthorization(CorePermissions.CompanyView);

        group.MapPost("/currencies", async (
            ICompanySettingsService service,
            UpsertCurrencyRequest request,
            CancellationToken ct) =>
        {
            var result = await service.UpsertCurrencyAsync(request, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.CompanyManage);

        group.MapPatch("/currencies/{code}", async (
            ICompanySettingsService service,
            string code,
            ToggleCurrencyRequest request,
            CancellationToken ct) =>
        {
            var result = await service.ToggleCurrencyAsync(code, request.IsEnabled, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.CompanyManage);

        // Tax codes
        group.MapGet("/tax-codes", async (
            ITaxCodeService service,
            string? taxType,
            bool? isActive,
            CancellationToken ct) =>
        {
            var items = await service.ListAsync(taxType, isActive, ct).ConfigureAwait(false);
            return Results.Ok(items);
        }).RequireAuthorization(CorePermissions.TaxCodeView);

        group.MapPost("/tax-codes", async (
            ITaxCodeService service,
            CreateTaxCodeRequest request,
            CancellationToken ct) =>
        {
            var result = await service.CreateAsync(request, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"/api/v1/core/tax-codes/{result.Value.Id}", result.Value)
                : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.TaxCodeManage);

        group.MapPatch("/tax-codes/{id:guid}", async (
            ITaxCodeService service,
            Guid id,
            UpdateTaxCodeRequest request,
            CancellationToken ct) =>
        {
            var result = await service.UpdateAsync(id, request, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.TaxCodeManage);

        group.MapPost("/tax-codes/{id:guid}/rates", async (
            ITaxCodeService service,
            Guid id,
            AddTaxCodeRateRequest request,
            CancellationToken ct) =>
        {
            var result = await service.AddRateAsync(id, request, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.TaxCodeManage);

        group.MapGet("/tax-codes/resolve", async (
            ITaxCodeProvider provider,
            [FromQuery] string code,
            [FromQuery] DateOnly date,
            CancellationToken ct) =>
        {
            var result = await provider.ResolveAsync(code, date, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.TaxCodeView);

        group.MapDelete("/tax-codes/{id:guid}", async (
            ITaxCodeService service,
            Guid id,
            CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.TaxCodeManage)
          .WithSummary("Delete an unused tax code");

        // Fiscal years & periods
        group.MapGet("/fiscal-years", async (
            IFiscalCalendarService service,
            CancellationToken ct) =>
        {
            var items = await service.ListYearsAsync(ct).ConfigureAwait(false);
            return Results.Ok(items);
        }).RequireAuthorization(CorePermissions.FiscalCalendarView);

        group.MapPost("/fiscal-years", async (
            IFiscalCalendarService service,
            CreateFiscalYearRequest request,
            CancellationToken ct) =>
        {
            var result = await service.CreateYearAsync(request, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"/api/v1/core/fiscal-years/{result.Value.Id}", result.Value)
                : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.FiscalCalendarManage);

        group.MapPost("/fiscal-years/{id:guid}/generate-periods", async (
            IFiscalCalendarService service,
            Guid id,
            GenerateFiscalPeriodsRequest? request,
            CancellationToken ct) =>
        {
            var result = await service.GeneratePeriodsAsync(id, request?.IncludeAdjustmentPeriod ?? false, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.FiscalCalendarManage);

        group.MapGet("/fiscal-periods", async (
            IFiscalCalendarService service,
            int? yearLabel,
            CancellationToken ct) =>
        {
            var items = await service.ListPeriodsAsync(yearLabel, ct).ConfigureAwait(false);
            return Results.Ok(items);
        }).RequireAuthorization(CorePermissions.FiscalCalendarView);

        group.MapDelete("/fiscal-years/{id:guid}", async (
            IFiscalCalendarService service,
            Guid id,
            CancellationToken ct) =>
        {
            var result = await service.DeleteYearAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.FiscalCalendarManage)
          .WithSummary("Delete an unused fiscal year");

        // Exchange rates (hidden from foreman / superintendent via core.exchange_rate.view permission)
        group.MapGet("/exchange-rates", async (
            IExchangeRateService service,
            string? fromCurrency,
            string? toCurrency,
            string? rateType,
            Guid? projectId,
            DateOnly? rateDateFrom,
            DateOnly? rateDateTo,
            CancellationToken ct) =>
        {
            var items = await service.ListAsync(fromCurrency, toCurrency, rateType, projectId, rateDateFrom, rateDateTo, ct).ConfigureAwait(false);
            return Results.Ok(items);
        }).RequireAuthorization(CorePermissions.ExchangeRateView);

        group.MapPost("/exchange-rates", async (
            IExchangeRateService service,
            CreateExchangeRateRequest request,
            CancellationToken ct) =>
        {
            var result = await service.CreateAsync(request, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"/api/v1/core/exchange-rates/{result.Value.Id}", result.Value)
                : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.ExchangeRateManage);

        group.MapPost("/exchange-rates:bulk", async (
            IExchangeRateService service,
            IReadOnlyList<CreateExchangeRateRequest> requests,
            CancellationToken ct) =>
        {
            var result = await service.BulkCreateAsync(requests, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.ExchangeRateManage);

        group.MapGet("/exchange-rates/resolve", async (
            IExchangeRateProvider provider,
            [FromQuery] string from,
            [FromQuery] string to,
            [FromQuery] DateOnly date,
            [FromQuery] string? type,
            [FromQuery] Guid? projectId,
            CancellationToken ct) =>
        {
            var result = await provider.GetRateAsync(from, to, date, type ?? "spot", projectId, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.ExchangeRateView);

        group.MapDelete("/exchange-rates/{id:guid}", async (
            IExchangeRateService service,
            Guid id,
            CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.ExchangeRateManage)
          .WithSummary("Delete an exchange rate entry");

        // Holidays
        group.MapGet("/holidays", async (
            IHolidayService service,
            Guid? projectId,
            int? year,
            CancellationToken ct) =>
        {
            var items = await service.ListAsync(projectId, year, ct).ConfigureAwait(false);
            return Results.Ok(items);
        }).RequireAuthorization(CorePermissions.CalendarView);

        group.MapPost("/holidays", async (
            IHolidayService service,
            CreateHolidayRequest request,
            CancellationToken ct) =>
        {
            var result = await service.CreateAsync(request, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"/api/v1/core/holidays/{result.Value.Id}", result.Value)
                : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.CalendarManage);

        group.MapPatch("/holidays/{id:guid}", async (
            IHolidayService service,
            Guid id,
            UpdateHolidayRequest request,
            CancellationToken ct) =>
        {
            var result = await service.UpdateAsync(id, request, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.CalendarManage);

        group.MapDelete("/holidays/{id:guid}", async (
            IHolidayService service,
            Guid id,
            CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.CalendarManage);

        // Housekeeping (§7.6)
        group.MapGet("/reference-usage", async (
            ICoreHousekeepingService housekeeping,
            [FromQuery] string entityType,
            [FromQuery] Guid entityId,
            CancellationToken ct) =>
        {
            var result = await housekeeping.CheckReferenceUsageAsync(entityType, entityId, ct).ConfigureAwait(false);
            return ToHttp(result);
        }).RequireAuthorization(CorePermissions.ProjectView)
          .WithSummary("Check cross-module reference usage for a Core entity");

        group.MapGet("/lookups", async (
            ICoreHousekeepingService housekeeping,
            CancellationToken ct) =>
        {
            var dto = await housekeeping.GetLookupsAsync(ct).ConfigureAwait(false);
            return Results.Ok(dto);
        }).RequireAuthorization(CorePermissions.ProjectView)
          .WithSummary("List lightweight Core lookup values for dropdowns");
    }

    private static IResult ToHttp<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);

    private static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
