using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Units;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Construction.Core.Integration.Tests;

[Trait("Category", "Integration")]
public sealed class CostCodeEndToEndHttpTests(CoreHttpPostgresFixture fixture)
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
                    ["ConnectionStrings:Default"] = fixture.AppConnectionString
                });
            });
        });
    }

    [DockerFact]
    public async Task OpenApi_IncludesCostCodeRoutes()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"/api/v1/core/cost-codes\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/cost-codes/tree\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/cost-codes/{id}\"", json, StringComparison.Ordinal);
    }

    [DockerFact]
    public async Task CostCodes_RequirePermission()
    {
        await using var factory = CreateFactory();

        var unauthClient = factory.CreateClient();
        var unauthResponse = await unauthClient.GetAsync("/api/v1/core/cost-codes");
        var unauthBody = await unauthResponse.Content.ReadAsStringAsync();
        Assert.True(
            unauthResponse.StatusCode == HttpStatusCode.Unauthorized,
            $"Expected 401 but got {(int)unauthResponse.StatusCode}: {unauthBody}");

        var (_, _, viewOnlyToken) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.CostCodeView);
        var viewOnlyClient = factory.CreateClient();
        viewOnlyClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", viewOnlyToken);

        var forbidden = await viewOnlyClient.PostAsJsonAsync(
            "/api/v1/core/cost-codes",
            new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: false));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [DockerFact]
    public async Task CostCodes_FullHttpFlow_BuildTreeAndRetire()
    {
        await using var factory = CreateFactory();
        var (_, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.CostCodeView,
            CorePermissions.CostCodeManage,
            CorePermissions.UnitView,
            CorePermissions.UnitManage);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // A default unit must exist before a cost code can point at it.
        var unitResponse = await client.PostAsJsonAsync(
            "/api/v1/core/units",
            new CreateUnitRequest("m2", "متر مربع", "Square Metre", UnitDimensions.Area, 1));
        Assert.Equal(HttpStatusCode.Created, unitResponse.StatusCode);

        // 1. Create a grouping root -> 201 with an ETag
        var rootResponse = await client.PostAsJsonAsync(
            "/api/v1/core/cost-codes",
            new CreateCostCodeRequest("07", "أعمال العزل", "Waterproofing", 7, IsPostable: false));
        var rootBody = await rootResponse.Content.ReadAsStringAsync();
        Assert.True(
            rootResponse.StatusCode == HttpStatusCode.Created,
            $"Expected 201 but got {(int)rootResponse.StatusCode}: {rootBody}");
        var root = await rootResponse.Content.ReadFromJsonAsync<CostCodeSummary>();
        Assert.NotNull(root);
        Assert.Equal("07", root.Code);
        Assert.Equal(1, root.Level);
        Assert.Equal("07", root.Path);
        Assert.False(root.IsPostable);
        Assert.True(root.IsActive);
        Assert.Equal(ETagHelper.ToETag(root.RowVersion), rootResponse.Headers.ETag?.Tag);

        // 2. Create a postable child -> level 2, dotted path
        var childResponse = await client.PostAsJsonAsync(
            "/api/v1/core/cost-codes",
            new CreateCostCodeRequest(
                "010", "عزل رول", "Roll Waterproofing", 1,
                IsPostable: true, ParentId: root.Id,
                Category: CostCodeCategories.Material, DefaultUnitCode: "m2"));
        Assert.Equal(HttpStatusCode.Created, childResponse.StatusCode);
        var child = await childResponse.Content.ReadFromJsonAsync<CostCodeSummary>();
        Assert.NotNull(child);
        Assert.Equal(2, child.Level);
        Assert.Equal("07.010", child.Path);
        Assert.Equal(root.Id, child.ParentId);
        Assert.Equal(CostCodeCategories.Material, child.Category);
        Assert.Equal("m2", child.DefaultUnitCode);

        // 3. A duplicate code is a 409 conflict
        var duplicateResponse = await client.PostAsJsonAsync(
            "/api/v1/core/cost-codes",
            new CreateCostCodeRequest("07", "عزل", "Waterproofing", 7, IsPostable: false));
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);
        var duplicateProblem = await duplicateResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            CoreErrorCodes.CostCodeCodeDuplicate,
            duplicateProblem.GetProperty("code").GetString());

        // 4. A postable code without a category is a validation problem
        var noCategoryResponse = await client.PostAsJsonAsync(
            "/api/v1/core/cost-codes",
            new CreateCostCodeRequest("011", "عزل مائي", "Waterproofing", 2, IsPostable: true));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noCategoryResponse.StatusCode);
        var noCategoryProblem = await noCategoryResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            CoreErrorCodes.CostCodeCategoryRequired,
            noCategoryProblem.GetProperty("code").GetString());

        // 5. An unknown default unit is a validation problem
        var badUnitResponse = await client.PostAsJsonAsync(
            "/api/v1/core/cost-codes",
            new CreateCostCodeRequest(
                "012", "عزل", "Waterproofing", 3,
                IsPostable: false, DefaultUnitCode: "nosuchunit"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badUnitResponse.StatusCode);
        var badUnitProblem = await badUnitResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(CoreErrorCodes.UnitNotFound, badUnitProblem.GetProperty("code").GetString());

        // 6. The tree returns both nodes in hierarchy order
        var treeResponse = await client.GetAsync("/api/v1/core/cost-codes/tree");
        Assert.Equal(HttpStatusCode.OK, treeResponse.StatusCode);
        var tree = await treeResponse.Content.ReadFromJsonAsync<List<CostCodeSummary>>();
        Assert.NotNull(tree);
        Assert.Equal(2, tree.Count);
        Assert.Equal("07", tree[0].Code);
        Assert.Equal("07.010", tree[1].Code);
        Assert.Equal("07.010", tree[1].Path);

        // 7. Listing by parent returns only the child
        var childrenResponse = await client.GetAsync($"/api/v1/core/cost-codes?parentId={root.Id}");
        Assert.Equal(HttpStatusCode.OK, childrenResponse.StatusCode);
        var children = await childrenResponse.Content.ReadFromJsonAsync<List<CostCodeSummary>>();
        Assert.NotNull(children);
        Assert.Single(children);
        Assert.Equal("07.010", children[0].Code);

        // 8. GET by id carries the ETag
        var getResponse = await client.GetAsync($"/api/v1/core/cost-codes/{child.Id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var childEtag = getResponse.Headers.ETag?.Tag;
        Assert.Equal(ETagHelper.ToETag(child.RowVersion), childEtag);

        // 9. PATCH without If-Match is rejected
        var patchWithoutIfMatch = new HttpRequestMessage(
            HttpMethod.Patch, $"/api/v1/core/cost-codes/{child.Id}")
        {
            Content = JsonContent.Create(
                new UpdateCostCodeRequest("عزل رول معدّل", "Roll Waterproofing v2", 2))
        };
        var missingIfMatch = await client.SendAsync(patchWithoutIfMatch);
        Assert.Equal(HttpStatusCode.PreconditionRequired, missingIfMatch.StatusCode);

        // 10. PATCH with a stale ETag is a 412
        var stalePatch = new HttpRequestMessage(
            HttpMethod.Patch, $"/api/v1/core/cost-codes/{child.Id}")
        {
            Content = JsonContent.Create(
                new UpdateCostCodeRequest("عزل رول معدّل", "Roll Waterproofing v2", 2))
        };
        stalePatch.Headers.TryAddWithoutValidation("If-Match", "\"999999\"");
        var staleResponse = await client.SendAsync(stalePatch);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleResponse.StatusCode);

        // 11. PATCH with the current ETag succeeds and rotates it
        var validPatch = new HttpRequestMessage(
            HttpMethod.Patch, $"/api/v1/core/cost-codes/{child.Id}")
        {
            Content = JsonContent.Create(
                new UpdateCostCodeRequest(
                    "عزل رول معدّل", "Roll Waterproofing v2", 2,
                    CostCodeCategories.Subcontract, "m2"))
        };
        validPatch.Headers.TryAddWithoutValidation("If-Match", childEtag!);
        var patchResponse = await client.SendAsync(validPatch);
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);
        var patched = await patchResponse.Content.ReadFromJsonAsync<CostCodeSummary>();
        Assert.NotNull(patched);
        Assert.Equal("Roll Waterproofing v2", patched.NameEn);
        Assert.Equal(CostCodeCategories.Subcontract, patched.Category);
        Assert.NotEqual(childEtag, patchResponse.Headers.ETag?.Tag);

        // 12. Deactivating the parent fails while the child is active
        var parentDeactivate = await client.PostAsync(
            $"/api/v1/core/cost-codes/{root.Id}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, parentDeactivate.StatusCode);
        var parentProblem = await parentDeactivate.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            CoreErrorCodes.CostCodeHasActiveChildren,
            parentProblem.GetProperty("code").GetString());

        // 13. Deactivating the child succeeds, then the parent can be retired
        var childDeactivate = await client.PostAsync(
            $"/api/v1/core/cost-codes/{child.Id}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, childDeactivate.StatusCode);
        var deactivatedChild = await childDeactivate.Content.ReadFromJsonAsync<CostCodeSummary>();
        Assert.NotNull(deactivatedChild);
        Assert.False(deactivatedChild.IsActive);

        var parentDeactivateRetry = await client.PostAsync(
            $"/api/v1/core/cost-codes/{root.Id}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, parentDeactivateRetry.StatusCode);

        // 14. Reactivating the child brings it back
        var reactivateResponse = await client.PostAsync(
            $"/api/v1/core/cost-codes/{child.Id}/reactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, reactivateResponse.StatusCode);
        var reactivated = await reactivateResponse.Content.ReadFromJsonAsync<CostCodeSummary>();
        Assert.NotNull(reactivated);
        Assert.True(reactivated.IsActive);

        // 15. Filtering by active state excludes the retired parent
        var activeOnly = await client.GetAsync("/api/v1/core/cost-codes?isActive=true");
        Assert.Equal(HttpStatusCode.OK, activeOnly.StatusCode);
        var activeCodes = await activeOnly.Content.ReadFromJsonAsync<List<CostCodeSummary>>();
        Assert.NotNull(activeCodes);
        Assert.Single(activeCodes);
        Assert.Equal("07.010", activeCodes[0].Code);
    }
}
