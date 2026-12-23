using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Jobs;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Core.Integration.Tests.Settings;

[Trait("Category", "Integration")]
public sealed class CorE1IntegrationTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppConnectionString,
                    ["Jwt:SigningKey"] = "integration-test-signing-key-at-least-32-chars",
                    ["Jwt:Issuer"] = "construction-connect-test",
                    ["Jwt:Audience"] = "construction-connect-test",
                    ["Security:EncryptionKey"] = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="
                });
            });
        });
    }

    private static HttpClient CreateAuthedClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [DockerFact]
    public async Task CompanySettings_AndCurrencies_EnforceBaseCurrencyLock_BR_COR_01()
    {
        using var factory = CreateFactory();
        var (tenantId, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.CompanyView,
            CorePermissions.CompanyManage);

        using var client = CreateAuthedClient(factory, token);

        var getInitial = await client.GetAsync("/api/v1/core/company-settings");
        getInitial.EnsureSuccessStatusCode();
        var initialEtag = getInitial.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(initialEtag));
        var initial = await getInitial.Content.ReadFromJsonAsync<CompanySettingsDto>();
        Assert.NotNull(initial);
        Assert.Equal("EGP", initial.BaseCurrency);
        Assert.False(initial.BaseCurrencyLocked);

        // Stale If-Match returns 412 PreconditionFailed
        using var staleReq = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/core/company-settings")
        {
            Content = JsonContent.Create(new UpdateCompanySettingsRequest(LegalNameAr: "شركة قديمة"))
        };
        staleReq.Headers.TryAddWithoutValidation("If-Match", "\"999999\"");
        var staleRes = await client.SendAsync(staleReq);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleRes.StatusCode);

        // Changing base currency before any project exists succeeds (with matching ETag)
        using var updateReq = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/core/company-settings")
        {
            Content = JsonContent.Create(new UpdateCompanySettingsRequest(
                LegalNameAr: "شركة البنيان",
                BaseCurrency: "SAR"))
        };
        updateReq.Headers.TryAddWithoutValidation("If-Match", initialEtag);
        var updateRes = await client.SendAsync(updateReq);
        updateRes.EnsureSuccessStatusCode();
        var updated = await updateRes.Content.ReadFromJsonAsync<CompanySettingsDto>();
        Assert.NotNull(updated);
        Assert.Equal("SAR", updated.BaseCurrency);

        // Disabling base currency is rejected
        var disableRes = await client.PatchAsJsonAsync("/api/v1/core/currencies/SAR", new ToggleCurrencyRequest(false));
        Assert.Equal(HttpStatusCode.Conflict, disableRes.StatusCode);

        // Seed a project for the tenant -> base currency becomes locked
        var tenant = TenantId.From(tenantId);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var setter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = setter.BeginScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

            var clientParty = Party.Create(
                Guid.CreateVersion7(), tenant, "PTY-L1", PartyKind.Company, "client", "EG", false, nameAr: "عميل");
            clientParty.Roles.Add(PartyRole.Create(
                Guid.CreateVersion7(), tenant, clientParty.Id, PartyRoleType.Client, false));
            db.Parties.Add(clientParty);
            db.Projects.Add(Project.Create(
                Guid.CreateVersion7(), tenant, "PRJ-L1", "مشروع", ProjectType.Commercial, "SAR",
                clientPartyId: clientParty.Id, plannedStartDate: new DateOnly(2026, 1, 1), plannedEndDate: new DateOnly(2026, 12, 31)));
            await db.SaveChangesAsync();
        }

        using var lockedReq = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/core/company-settings")
        {
            Content = JsonContent.Create(new UpdateCompanySettingsRequest(BaseCurrency: "USD"))
        };
        lockedReq.Headers.TryAddWithoutValidation("If-Match", updateRes.Headers.ETag?.Tag);
        var lockedRes = await client.SendAsync(lockedReq);
        Assert.Equal(HttpStatusCode.Conflict, lockedRes.StatusCode);
    }

    [DockerFact]
    public async Task TaxCodes_AndFiscalCalendar_ResolveRatesAndPeriods_BR_COR_04_07_08()
    {
        using var factory = CreateFactory();
        var (_, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.TaxCodeView,
            CorePermissions.TaxCodeManage,
            CorePermissions.FiscalCalendarView,
            CorePermissions.FiscalCalendarManage);

        using var client = CreateAuthedClient(factory, token);

        var createTax = await client.PostAsJsonAsync("/api/v1/core/tax-codes", new CreateTaxCodeRequest(
            "VAT14", "ضريبة القيمة المضافة", "VAT 14%", "vat", "both",
            IsRecoverable: true, IsDefault: true, InitialRatePercent: 14m, EffectiveFrom: new DateOnly(2025, 1, 1)));
        createTax.EnsureSuccessStatusCode();
        var vat = await createTax.Content.ReadFromJsonAsync<TaxCodeDto>();
        Assert.NotNull(vat);

        var addRate = await client.PostAsJsonAsync($"/api/v1/core/tax-codes/{vat.Id}/rates",
            new AddTaxCodeRateRequest(15m, new DateOnly(2026, 7, 1)));
        addRate.EnsureSuccessStatusCode();
        var updatedVat = await addRate.Content.ReadFromJsonAsync<TaxCodeDto>();
        Assert.NotNull(updatedVat);
        Assert.Equal(2, updatedVat.Rates.Count);
        Assert.Equal(new DateOnly(2026, 6, 30), updatedVat.Rates[0].EffectiveTo);

        var oldRate = await client.GetFromJsonAsync<TaxRateResolutionDto>("/api/v1/core/tax-codes/resolve?code=VAT14&date=2026-06-15");
        var newRate = await client.GetFromJsonAsync<TaxRateResolutionDto>("/api/v1/core/tax-codes/resolve?code=VAT14&date=2026-07-15");
        Assert.Equal(14m, oldRate!.RatePercent);
        Assert.Equal(15m, newRate!.RatePercent);

        var createFy = await client.PostAsJsonAsync("/api/v1/core/fiscal-years", new CreateFiscalYearRequest(
            2026, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), GeneratePeriods: true, IncludeAdjustmentPeriod: true));
        createFy.EnsureSuccessStatusCode();
        var fy2026 = await createFy.Content.ReadFromJsonAsync<FiscalYearDto>();
        Assert.NotNull(fy2026);
        Assert.Equal(13, fy2026.Periods.Count);

        // Gap between FY2026 and FY2028 is rejected
        var gapFy = await client.PostAsJsonAsync("/api/v1/core/fiscal-years", new CreateFiscalYearRequest(
            2028, new DateOnly(2028, 1, 1), new DateOnly(2028, 12, 31)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, gapFy.StatusCode);
    }

    [DockerFact]
    public async Task ExchangeRates_Holidays_AndJobs_WorkEndToEndInRealPostgres()
    {
        using var factory = CreateFactory();
        var (tenantId, userId, financeToken) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.CompanyView,
            CorePermissions.CompanyManage,
            CorePermissions.ExchangeRateView,
            CorePermissions.ExchangeRateManage,
            CorePermissions.FiscalCalendarView,
            CorePermissions.FiscalCalendarManage,
            CorePermissions.CalendarView,
            CorePermissions.CalendarManage);

        var (_, _, siteToken) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.CalendarView);

        var tenant = TenantId.From(tenantId);
        await using (var platScope = factory.Services.CreateAsyncScope())
        {
            var platSetter = platScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = platSetter.BeginScope(tenant);
            var platDb = platScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            await platDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.users SET status = 'active' WHERE id = {userId};");
        }

        using var financeClient = CreateAuthedClient(factory, financeToken);
        using var siteClient = CreateAuthedClient(factory, siteToken);

        // Site user without core.exchange_rate.view is denied (BR-X-06)
        var denied = await siteClient.GetAsync("/api/v1/core/exchange-rates");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        // Ensure USD currency enabled and stale rate added
        await financeClient.GetFromJsonAsync<CompanySettingsDto>("/api/v1/core/company-settings");
        var addUsd = await financeClient.PostAsJsonAsync("/api/v1/core/currencies", new UpsertCurrencyRequest(
            "USD", "دولار أمريكي", "US Dollar", "$", 2, IsEnabled: true));
        addUsd.EnsureSuccessStatusCode();

        var clock = factory.Services.GetRequiredService<IClock>();
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var staleDate = today.AddDays(-20);

        var addRate = await financeClient.PostAsJsonAsync("/api/v1/core/exchange-rates", new CreateExchangeRateRequest(
            "USD", "EGP", "spot", 48.50m, staleDate));
        addRate.EnsureSuccessStatusCode();

        var resolved = await financeClient.GetFromJsonAsync<ExchangeRateResolutionDto>(
            $"/api/v1/core/exchange-rates/resolve?from=USD&to=EGP&date={today:yyyy-MM-dd}");
        Assert.NotNull(resolved);
        Assert.Equal(48.50m, resolved.Rate);
        Assert.True(resolved.IsStale);

        var inverse = await financeClient.GetFromJsonAsync<ExchangeRateResolutionDto>(
            $"/api/v1/core/exchange-rates/resolve?from=EGP&to=USD&date={today:yyyy-MM-dd}");
        Assert.NotNull(inverse);
        Assert.True(inverse.IsInverse);

        // Holidays + ICoreCalendar
        var projectId = Guid.CreateVersion7();
        var thursday = new DateOnly(2026, 12, 17);
        var friday = new DateOnly(2026, 12, 18);
        await financeClient.PostAsJsonAsync("/api/v1/core/holidays", new CreateHolidayRequest(
            "company", thursday, "holiday", "إجازة رسمية", "Public Holiday"));
        await financeClient.PostAsJsonAsync("/api/v1/core/holidays", new CreateHolidayRequest(
            "project", friday, "working_day", "يوم عمل إضافي", "Overtime Day", projectId));

        await using (var calScope = factory.Services.CreateAsyncScope())
        {
            var setter = calScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = setter.BeginScope(tenant);
            var calendar = calScope.ServiceProvider.GetRequiredService<ICoreCalendar>();
            Assert.False(await calendar.IsWorkingDayAsync(projectId, thursday));
            Assert.True(await calendar.IsWorkingDayAsync(projectId, friday));
        }

        // Run real CoreFxStaleCheckJob and CoreFiscalYearReminderJob
        var fxJob = factory.Services.GetServices<IJob>().Single(j => j.JobName == CoreFxStaleCheckJob.Name);
        var fyJob = factory.Services.GetServices<IJob>().Single(j => j.JobName == CoreFiscalYearReminderJob.Name);

        await fxJob.RunAsync(new JobContext(tenant, Guid.CreateVersion7(), clock, "UTC"), CancellationToken.None);
        await fyJob.RunAsync(new JobContext(tenant, Guid.CreateVersion7(), clock, "UTC"), CancellationToken.None);

        await using (var verifyScope = factory.Services.CreateAsyncScope())
        {
            var setter = verifyScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = setter.BeginScope(tenant);
            var platDb = verifyScope.ServiceProvider.GetRequiredService<PlatformDbContext>();

            var fxNotifs = await platDb.Database
                .SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value"
                    FROM platform.notifications
                    WHERE tenant_id = {tenantId} AND template_code = {CoreFxStaleCheckJob.TemplateFxStale}
                    """)
                .SingleAsync();
            var fyNotifs = await platDb.Database
                .SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value"
                    FROM platform.notifications
                    WHERE tenant_id = {tenantId} AND template_code = {CoreFiscalYearReminderJob.TemplateFiscalYearMissing}
                    """)
                .SingleAsync();

            Assert.Equal(1, fxNotifs);
            Assert.Equal(1, fyNotifs);
        }
    }

    [DockerFact]
    public async Task Lookups_ReferenceUsage_DeleteExchangeRate_AndFinanceMaterialSeeds_WorkInRealPostgres()
    {
        using var factory = CreateFactory();
        var (tenantId, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.CompanyView,
            CorePermissions.CompanyManage,
            CorePermissions.ExchangeRateView,
            CorePermissions.ExchangeRateManage,
            CorePermissions.TaxCodeView,
            CorePermissions.MaterialView,
            CorePermissions.ProjectView,
            CorePermissions.SeedRun);

        using var client = CreateAuthedClient(factory, token);

        var lookups = await client.GetFromJsonAsync<CoreLookupsDto>("/api/v1/core/lookups");
        Assert.NotNull(lookups);
        Assert.NotEmpty(lookups.PartyKinds);
        Assert.NotEmpty(lookups.ProjectTypes);

        var usage = await client.GetFromJsonAsync<IReadOnlyList<ReferenceUsage>>(
            $"/api/v1/core/reference-usage?entityType=tax_code&entityId={Guid.CreateVersion7()}");
        Assert.NotNull(usage);
        Assert.Empty(usage);

        // Run currencies, tax_codes, and material_catalog seeds + core_seed_apply job
        var seedCurrencies = await client.PostAsJsonAsync("/api/v1/core/seed:run", new RunSeedRequest("currencies"));
        seedCurrencies.EnsureSuccessStatusCode();
        var seedTaxes = await client.PostAsJsonAsync("/api/v1/core/seed:run", new RunSeedRequest("tax_codes"));
        seedTaxes.EnsureSuccessStatusCode();
        var seedMaterials = await client.PostAsJsonAsync("/api/v1/core/seed:run", new RunSeedRequest("material_catalog"));
        seedMaterials.EnsureSuccessStatusCode();

        // Add and delete an exchange rate
        var addRate = await client.PostAsJsonAsync("/api/v1/core/exchange-rates", new CreateExchangeRateRequest(
            "USD", "EGP", "spot", 49.00m, new DateOnly(2026, 12, 1)));
        addRate.EnsureSuccessStatusCode();
        var rate = await addRate.Content.ReadFromJsonAsync<ExchangeRateDto>();
        Assert.NotNull(rate);

        var delRate = await client.DeleteAsync($"/api/v1/core/exchange-rates/{rate.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delRate.StatusCode);

        var clock = factory.Services.GetRequiredService<IClock>();
        var seedJob = factory.Services.GetServices<IJob>().Single(j => j.JobName == CoreSeedApplyJob.Name);
        await seedJob.RunAsync(new JobContext(TenantId.From(tenantId), Guid.CreateVersion7(), clock, "UTC"), CancellationToken.None);

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var setter = verifyScope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var _ = setter.BeginScope(TenantId.From(tenantId));
        var db = verifyScope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(23, await db.MaterialCategories.CountAsync());
        Assert.True(await db.Materials.CountAsync() >= 250);
    }
}
