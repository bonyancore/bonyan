using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Core.Integration.Tests;

/// <summary>
/// COR-109 over real HTTP and PostgreSQL (RLS on): creating and editing tenant trades and
/// trade templates. The happy path, the validation codes and the If-Match rules.
/// </summary>
public sealed class TradeCrudEndToEndHttpTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private static readonly string[] Permissions =
    [
        CorePermissions.TradeView, CorePermissions.TradeManage,
        CorePermissions.TemplateView, CorePermissions.TemplateManage,
    ];

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppConnectionString,
                    ["Core:Parties:BankAccountFingerprintKey"] = "integration-test-fingerprint-key-0123456789abcdef",
                }));
        });

    private sealed record Actor(Guid TenantId, Guid UserId, HttpClient Client);

    private static async Task<Actor> NewActorAsync(
        WebApplicationFactory<Program> factory, params string[] permissions)
    {
        var (tenantId, userId, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(factory.Services, permissions);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new Actor(tenantId, userId, client);
    }

    private static async Task SeedUnitsAsync(WebApplicationFactory<Program> factory, Guid tenantId)
    {
        var tenant = TenantId.From(tenantId);
        using var scope = factory.Services.CreateScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantSetter>().BeginScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        db.Units.Add(Unit.Create(Guid.NewGuid(), tenant, "m2", "متر مربع", "Square metre", UnitDimensions.Area, 1));
        db.Units.Add(Unit.Create(Guid.NewGuid(), tenant, "m3", "متر مكعب", "Cubic metre", UnitDimensions.Volume, 2));
        await db.SaveChangesAsync();
    }

    private static HttpRequestMessage Patch(string url, object body, string? etag = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(body) };
        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return request;
    }

    private static HttpRequestMessage Put(string url, object body, string? etag = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body) };
        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return request;
    }

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private static async Task<TradeSummary> CreateTradeAsync(
        Actor actor, string code, string nameEn = "Waterproofing", string unit = "m2")
    {
        var response = await actor.Client.PostAsJsonAsync("/api/v1/core/trades",
            new CreateTradeRequest(code, "عزل", nameEn, unit, "quantity"));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TradeSummary>())!;
    }

    [DockerFact]
    public async Task Trades_CreateEditAndDisable_OverHttp()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory, Permissions);
        await SeedUnitsAsync(factory, actor.TenantId);

        // Create: 201, ETag and Location.
        var created = await actor.Client.PostAsJsonAsync("/api/v1/core/trades",
            new CreateTradeRequest("CR-07", "عزل", "Waterproofing", "m2", "quantity",
                SecondaryUnitCode: "m3", TypicalMeasureText: "area", IsTimeRelated: true, SortOrder: 7));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var trade = (await created.Content.ReadFromJsonAsync<TradeSummary>())!;
        Assert.EndsWith($"/trades/{trade.Id}", created.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal(ETagHelper.ToETag(trade.RowVersion), created.Headers.ETag?.Tag);
        Assert.Equal(("CR-07", "m2", "m3", "quantity", true),
            (trade.Code, trade.PrimaryUnitCode, trade.SecondaryUnitCode, trade.DefaultProgressMethod, trade.IsTimeRelated));

        // The code is the stable key: a second trade with it is rejected.
        var duplicate = await actor.Client.PostAsJsonAsync("/api/v1/core/trades",
            new CreateTradeRequest("CR-07", "عزل ٢", "Waterproofing 2", "m2", "quantity"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(CoreErrorCodes.TradeCodeDuplicate, await ErrorCodeAsync(duplicate));

        var unknownUnit = await actor.Client.PostAsJsonAsync("/api/v1/core/trades",
            new CreateTradeRequest("CR-08", "عزل", "Waterproofing", "nope", "quantity"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknownUnit.StatusCode);
        Assert.Equal(CoreErrorCodes.TradeUnitUnknown, await ErrorCodeAsync(unknownUnit));

        var badMethod = await actor.Client.PostAsJsonAsync("/api/v1/core/trades",
            new CreateTradeRequest("CR-09", "عزل", "Waterproofing", "m2", "percent"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badMethod.StatusCode);
        Assert.Equal(CoreErrorCodes.ProgressMethodInvalid, await ErrorCodeAsync(badMethod));

        // PATCH: If-Match is required, a stale one fails, the right one edits and disables.
        var url = $"/api/v1/core/trades/{trade.Id}";
        var update = new UpdateTradeRequest("عزل مائي", "Waterproofing", "m2", "milestone", 9,
            SecondaryUnitCode: "m3", IsOptional: true, IsEnabled: false);

        Assert.Equal(HttpStatusCode.PreconditionRequired,
            (await actor.Client.SendAsync(Patch(url, update))).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed,
            (await actor.Client.SendAsync(Patch(url, update, "\"999999\""))).StatusCode);

        var patched = await actor.Client.SendAsync(Patch(url, update, ETagHelper.ToETag(trade.RowVersion)));
        Assert.True(patched.StatusCode == HttpStatusCode.OK, await patched.Content.ReadAsStringAsync());
        var edited = (await patched.Content.ReadFromJsonAsync<TradeSummary>())!;
        Assert.Equal(("عزل مائي", "milestone", 9, true, false),
            (edited.NameAr, edited.DefaultProgressMethod, edited.SortOrder, edited.IsOptional, edited.IsEnabled));
        Assert.NotEqual(trade.RowVersion, edited.RowVersion);
        Assert.Equal(ETagHelper.ToETag(edited.RowVersion), patched.Headers.ETag?.Tag);

        var enabledOnly = (await actor.Client.GetFromJsonAsync<List<TradeSummary>>("/api/v1/core/trades?isEnabled=true"))!;
        Assert.Empty(enabledOnly);
        Assert.Equal(edited.Id,
            Assert.Single((await actor.Client.GetFromJsonAsync<List<TradeSummary>>("/api/v1/core/trades"))!).Id);

        var missing = await actor.Client.SendAsync(Patch(
            $"/api/v1/core/trades/{Guid.NewGuid()}", update, ETagHelper.ToETag(edited.RowVersion)));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(CoreErrorCodes.TradeNotFound, await ErrorCodeAsync(missing));
    }

    [DockerFact]
    public async Task Templates_CreateEditAndReplaceItems_OverHttp()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory, Permissions);
        await SeedUnitsAsync(factory, actor.TenantId);
        var tradeA = await CreateTradeAsync(actor, "CR-A", "Waterproofing");
        var tradeB = await CreateTradeAsync(actor, "CR-B", "Lifts");

        // Create the header and its items in one call.
        var created = await actor.Client.PostAsJsonAsync("/api/v1/core/trade-templates",
            new CreateTradeTemplateRequest("TPL-CR", "تشطيب", "Fit-out", "residential", "وصف", "description",
            [
                new TemplateItemInput(tradeA.Id, "per_building", SortOrder: 1),
                new TemplateItemInput(tradeB.Id, "project", IncludeByDefault: false,
                    ProgressMethodOverride: "stage", CostCodeMode: "none", SortOrder: 2),
            ]));
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var template = (await created.Content.ReadFromJsonAsync<TemplateSummary>())!;
        Assert.Equal(("TPL-CR", "residential"), (template.Code, template.ProjectType));
        Assert.Equal(ETagHelper.ToETag(template.RowVersion), created.Headers.ETag?.Tag);
        Assert.EndsWith($"/trade-templates/{template.Id}", created.Headers.Location!.OriginalString, StringComparison.Ordinal);

        var detailUrl = $"/api/v1/core/trade-templates/{template.Id}";
        var detail = (await actor.Client.GetFromJsonAsync<TemplateDetail>(detailUrl))!;
        Assert.Collection(detail.Items,
            item =>
            {
                Assert.Equal((tradeA.Id, "per_building", "trade_defaults"),
                    (item.TradeId, item.Scope, item.CostCodeMode));
            },
            item =>
            {
                Assert.Equal((tradeB.Id, "project", "stage", "none", false),
                    (item.TradeId, item.Scope, item.ProgressMethodOverride, item.CostCodeMode, item.IncludeByDefault));
            });

        // Validation: duplicate code, unknown trade, unknown scope.
        var duplicate = await actor.Client.PostAsJsonAsync("/api/v1/core/trade-templates",
            new CreateTradeTemplateRequest("TPL-CR", "تشطيب ٢", "Fit-out 2"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(CoreErrorCodes.TemplateCodeDuplicate, await ErrorCodeAsync(duplicate));

        var unknownTrade = await actor.Client.PostAsJsonAsync("/api/v1/core/trade-templates",
            new CreateTradeTemplateRequest("TPL-CR-2", "تشطيب", "Fit-out",
                Items: [new TemplateItemInput(Guid.NewGuid(), "project")]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknownTrade.StatusCode);
        Assert.Equal(CoreErrorCodes.TemplateItemTradeUnknown, await ErrorCodeAsync(unknownTrade));

        var badScope = await actor.Client.PostAsJsonAsync("/api/v1/core/trade-templates",
            new CreateTradeTemplateRequest("TPL-CR-3", "تشطيب", "Fit-out",
                Items: [new TemplateItemInput(tradeA.Id, "per_galaxy")]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badScope.StatusCode);
        Assert.Equal(CoreErrorCodes.TemplateItemInvalid, await ErrorCodeAsync(badScope));

        // PATCH: If-Match rules, then rename and deactivate.
        var header = new UpdateTradeTemplateRequest("تشطيب سكني", "Residential fit-out", "residential",
            "وصف جديد", "new description", IsActive: false);
        Assert.Equal(HttpStatusCode.PreconditionRequired,
            (await actor.Client.SendAsync(Patch(detailUrl, header))).StatusCode);
        var patched = await actor.Client.SendAsync(Patch(detailUrl, header, ETagHelper.ToETag(template.RowVersion)));
        Assert.True(patched.StatusCode == HttpStatusCode.OK, await patched.Content.ReadAsStringAsync());
        var edited = (await patched.Content.ReadFromJsonAsync<TemplateSummary>())!;
        Assert.Equal(("تشطيب سكني", "new description", false),
            (edited.NameAr, (await actor.Client.GetFromJsonAsync<TemplateDetail>(detailUrl))!.DescriptionEn, edited.IsActive));

        // PUT items: replaces the list in one call, If-Match required.
        var itemsUrl = $"{detailUrl}/items";
        var onlyA = new ReplaceTemplateItemsRequest(
            [new TemplateItemInput(tradeA.Id, "per_floor", IncludeByDefault: false, SortOrder: 5)]);
        Assert.Equal(HttpStatusCode.PreconditionRequired,
            (await actor.Client.SendAsync(Put(itemsUrl, onlyA))).StatusCode);

        var duplicated = await actor.Client.SendAsync(Put(itemsUrl,
            new ReplaceTemplateItemsRequest(
                [new TemplateItemInput(tradeA.Id, "project"), new TemplateItemInput(tradeA.Id, "project")]),
            ETagHelper.ToETag(edited.RowVersion)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, duplicated.StatusCode);
        Assert.Equal(CoreErrorCodes.TemplateItemInvalid, await ErrorCodeAsync(duplicated));

        var replaced = await actor.Client.SendAsync(Put(itemsUrl, onlyA, ETagHelper.ToETag(edited.RowVersion)));
        Assert.True(replaced.StatusCode == HttpStatusCode.OK, await replaced.Content.ReadAsStringAsync());
        var replacedDetail = (await replaced.Content.ReadFromJsonAsync<TemplateDetail>())!;
        var single = Assert.Single(replacedDetail.Items);
        Assert.Equal((tradeA.Id, "per_floor", 5, false),
            (single.TradeId, single.Scope, single.SortOrder, single.IncludeByDefault));

        var missing = await actor.Client.SendAsync(Patch(
            $"/api/v1/core/trade-templates/{Guid.NewGuid()}", header, ETagHelper.ToETag(edited.RowVersion)));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(CoreErrorCodes.TemplateNotFound, await ErrorCodeAsync(missing));
    }

    [DockerFact]
    public async Task Trade_DefaultCostCode_IsValidatedAndCleared()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(
            factory, CorePermissions.TradeView, CorePermissions.TradeManage, CorePermissions.CostCodeManage);
        await SeedUnitsAsync(factory, actor.TenantId);
        var trade = await CreateTradeAsync(actor, "CR-D");

        var rootResponse = await actor.Client.PostAsJsonAsync("/api/v1/core/cost-codes",
            new CreateCostCodeRequest("CR-D.R", "عزل", "Waterproofing", 1, IsPostable: false));
        Assert.Equal(HttpStatusCode.Created, rootResponse.StatusCode);
        var root = (await rootResponse.Content.ReadFromJsonAsync<CostCodeSummary>())!;

        var leafResponse = await actor.Client.PostAsJsonAsync("/api/v1/core/cost-codes",
            new CreateCostCodeRequest("010", "عزل رول", "Roll", 1, IsPostable: true,
                ParentId: root.Id, Category: Construction.Core.Core.Domain.CostCodes.CostCodeCategories.Material,
                TradeId: trade.Id));
        Assert.Equal(HttpStatusCode.Created, leafResponse.StatusCode);
        var leaf = (await leafResponse.Content.ReadFromJsonAsync<CostCodeSummary>())!;

        var url = $"/api/v1/core/trades/{trade.Id}";
        var withCode = await actor.Client.SendAsync(Patch(url,
            new UpdateTradeRequest("عزل", "Waterproofing", "m2", "quantity", 1, DefaultCostCodeId: leaf.Id),
            ETagHelper.ToETag(trade.RowVersion)));
        Assert.True(withCode.StatusCode == HttpStatusCode.OK, await withCode.Content.ReadAsStringAsync());
        var updated = (await withCode.Content.ReadFromJsonAsync<TradeSummary>())!;
        Assert.Equal(leaf.Id, updated.DefaultCostCodeId);

        var unknown = await actor.Client.SendAsync(Patch(url,
            new UpdateTradeRequest("عزل", "Waterproofing", "m2", "quantity", 1, DefaultCostCodeId: Guid.NewGuid()),
            ETagHelper.ToETag(updated.RowVersion)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);
        Assert.Equal(CoreErrorCodes.CostCodeNotFound, await ErrorCodeAsync(unknown));

        var cleared = await actor.Client.SendAsync(Patch(url,
            new UpdateTradeRequest("عزل", "Waterproofing", "m2", "quantity", 1, DefaultCostCodeId: null),
            ETagHelper.ToETag(updated.RowVersion)));
        Assert.True(cleared.StatusCode == HttpStatusCode.OK, await cleared.Content.ReadAsStringAsync());
        Assert.Null((await cleared.Content.ReadFromJsonAsync<TradeSummary>())!.DefaultCostCodeId);
    }

    [DockerFact]
    public async Task DisableTrade_InUse_IsRejected()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(
            factory, CorePermissions.TradeView, CorePermissions.TradeManage, CorePermissions.CostCodeManage);
        await SeedUnitsAsync(factory, actor.TenantId);

        var used = await CreateTradeAsync(actor, "CR-U");
        var costCode = await actor.Client.PostAsJsonAsync("/api/v1/core/cost-codes",
            new CreateCostCodeRequest("CR-U.O.010", "أخرى", "Other", 1, true, null, "other", used.Id));
        Assert.True(costCode.StatusCode == HttpStatusCode.Created, await costCode.Content.ReadAsStringAsync());

        var blocked = await actor.Client.SendAsync(Patch(
            $"/api/v1/core/trades/{used.Id}",
            new UpdateTradeRequest("عزل", "Waterproofing", "m2", "quantity", 1, IsEnabled: false),
            ETagHelper.ToETag(used.RowVersion)));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(CoreErrorCodes.TradeInUse, await ErrorCodeAsync(blocked));

        // A trade no cost code or work package uses can still be turned off.
        var free = await CreateTradeAsync(actor, "CR-F");
        var disabled = await actor.Client.SendAsync(Patch(
            $"/api/v1/core/trades/{free.Id}",
            new UpdateTradeRequest("عزل", "Waterproofing", "m2", "quantity", 2, IsEnabled: false),
            ETagHelper.ToETag(free.RowVersion)));
        Assert.True(disabled.StatusCode == HttpStatusCode.OK, await disabled.Content.ReadAsStringAsync());
        Assert.False((await disabled.Content.ReadFromJsonAsync<TradeSummary>())!.IsEnabled);
    }

    [DockerFact]
    public async Task Writes_NeedTheManagePermissions()
    {
        await using var factory = CreateFactory();
        var viewer = await NewActorAsync(factory, CorePermissions.TradeView, CorePermissions.TemplateView);
        await SeedUnitsAsync(factory, viewer.TenantId);

        var trade = await viewer.Client.PostAsJsonAsync("/api/v1/core/trades",
            new CreateTradeRequest("CR-X", "عزل", "Waterproofing", "m2", "quantity"));
        Assert.Equal(HttpStatusCode.Forbidden, trade.StatusCode);

        var template = await viewer.Client.PostAsJsonAsync("/api/v1/core/trade-templates",
            new CreateTradeTemplateRequest("TPL-X", "تشطيب", "Fit-out"));
        Assert.Equal(HttpStatusCode.Forbidden, template.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await factory.CreateClient().PostAsJsonAsync("/api/v1/core/trades",
                new CreateTradeRequest("CR-Y", "عزل", "Waterproofing", "m2", "quantity"))).StatusCode);
    }
}
