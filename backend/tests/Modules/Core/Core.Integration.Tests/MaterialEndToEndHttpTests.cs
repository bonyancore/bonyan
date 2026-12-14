using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Units;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Core.Integration.Tests;

[Trait("Category", "Integration")]
public sealed class MaterialEndToEndHttpTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private WebApplicationFactory<Program> CreateFactory(bool requireReview = true)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppConnectionString,
                    ["Core:Materials:RequireReview"] = requireReview ? "true" : "false"
                });
            });
        });
    }

    private static HttpClient AuthClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [DockerFact]
    public async Task ImportMaterials_CreatesABatch()
    {
        await using var factory = CreateFactory(requireReview: false);
        var (tenantId, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.MaterialImport);
        await SeedImportNumberSeriesAsync(tenantId);
        var client = AuthClient(factory, token);

        using var content = new MultipartFormDataContent();
        var csv = "categoryCode,nameAr,nameEn,baseUnitCode\nCEM,أسمنت,Cement,kg\n";
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(fileContent, "file", "materials.csv");

        var response = await client.PostAsync("/api/v1/core/materials:import", content);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        var started = (await response.Content.ReadFromJsonAsync<MaterialImportStarted>(WebJson))!;
        Assert.NotEqual(Guid.Empty, started.ImportId);
        Assert.False(string.IsNullOrWhiteSpace(started.Status));
    }

    private async Task SeedImportNumberSeriesAsync(Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT set_config('app.tenant_id', @tenant::text, false);
            INSERT INTO platform.number_series (id, tenant_id, code, prefix, padding)
            VALUES (@id, @tenant, 'IMP', 'IMP-', 4)
            ON CONFLICT (tenant_id, code) DO NOTHING
            """, connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("tenant", tenantId);
        await command.ExecuteNonQueryAsync();
    }

    [DockerFact]
    public async Task OpenApi_IncludesMaterialRoutes()
    {
        await using var factory = CreateFactory();
        var response = await factory.CreateClient().GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"/api/v1/core/materials\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/{id}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/{id}/approve\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/{id}/deactivate\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/{id}/reactivate\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/{id}/aliases\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/{id}/aliases/{aliasId}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/{id}/merge\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/match\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/materials/{id}/alternatives\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/material-categories\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/material-categories/{id}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/material-categories/{id}/deactivate\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/material-categories/{id}/reactivate\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/material-categories/{id}/attributes\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/material-categories/{id}/attributes/{attrId}\"", json, StringComparison.Ordinal);
    }

    [DockerFact]
    public async Task Materials_RequirePermissions()
    {
        await using var factory = CreateFactory();

        var anonymous = await factory.CreateClient().GetAsync("/api/v1/core/materials");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var (_, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.MaterialView);
        var client = AuthClient(factory, token);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/core/materials")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/core/material-categories")).StatusCode);

        var createCategory = await client.PostAsJsonAsync("/api/v1/core/material-categories",
            new CreateMaterialCategoryRequest("CEM", "أسمنت", "Cement", 7, "high", 1));
        Assert.Equal(HttpStatusCode.Forbidden, createCategory.StatusCode);

        var createMaterial = await client.PostAsJsonAsync("/api/v1/core/materials",
            new CreateMaterialRequest(Guid.NewGuid(), "أسمنت", "Cement", "kg"));
        Assert.Equal(HttpStatusCode.Forbidden, createMaterial.StatusCode);

        var approve = await client.PostAsync($"/api/v1/core/materials/{Guid.NewGuid()}/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, approve.StatusCode);
    }

    [DockerFact]
    public async Task Materials_FullHttpFlow_Category_Material_Approve_Alias()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.MaterialView, CorePermissions.MaterialCreate, CorePermissions.MaterialManage,
            CorePermissions.MaterialManageCatalog,
            CorePermissions.UnitView, CorePermissions.UnitManage);
        var client = AuthClient(factory, token);
        var (_, approverToken) = await CoreEndToEndHttpTests.SeedSecondUserAsync(
            factory.Services, tenantId, CorePermissions.MaterialView, CorePermissions.MaterialApprove,
            CorePermissions.MaterialMerge);
        var approver = AuthClient(factory, approverToken);

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/core/units",
            new CreateUnitRequest("kg", "كيلوجرام", "Kilogram", UnitDimensions.Mass, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/core/units",
            new CreateUnitRequest("bag", "شكارة", "Bag", UnitDimensions.Count, 2))).StatusCode);

        // 1. category -> 201 + ETag, duplicate -> 409
        var categoryResponse = await client.PostAsJsonAsync("/api/v1/core/material-categories",
            new CreateMaterialCategoryRequest("CEM", "أسمنت", "Cement", 7, "high", 1, DefaultUnitCode: "kg"));
        Assert.Equal(HttpStatusCode.Created, categoryResponse.StatusCode);
        var category = await categoryResponse.Content.ReadFromJsonAsync<MaterialCategorySummary>(WebJson);
        Assert.NotNull(category);
        Assert.Equal("high", category.VolatilityClass);
        Assert.Equal(ETagHelper.ToETag(category.RowVersion), categoryResponse.Headers.ETag?.Tag);

        var duplicate = await client.PostAsJsonAsync("/api/v1/core/material-categories",
            new CreateMaterialCategoryRequest("cem", "أسمنت", "Cement", 7, "high", 1));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(CoreErrorCodes.MaterialCategoryCodeDuplicate,
            (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var badVolatility = await client.PostAsJsonAsync("/api/v1/core/material-categories",
            new CreateMaterialCategoryRequest("XYZ", "س", "X", 7, "wild", 1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badVolatility.StatusCode);

        // 2. PATCH needs If-Match
        var patchBody = JsonContent.Create(new UpdateMaterialCategoryRequest("أسمنت", "Cement", 10, 1, DefaultUnitCode: "kg"));
        var noIfMatch = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/core/material-categories/{category.Id}")
        { Content = patchBody };
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await client.SendAsync(noIfMatch)).StatusCode);

        var patch = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/core/material-categories/{category.Id}")
        { Content = JsonContent.Create(new UpdateMaterialCategoryRequest("أسمنت", "Cement", 10, 1, DefaultUnitCode: "kg")) };
        patch.Headers.TryAddWithoutValidation("If-Match", ETagHelper.ToETag(category.RowVersion));
        var patched = await client.SendAsync(patch);
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        Assert.Equal(10, (await patched.Content.ReadFromJsonAsync<MaterialCategorySummary>(WebJson))!.ValidityDays);

        // 3. specs schema
        var attributeResponse = await client.PostAsJsonAsync(
            $"/api/v1/core/material-categories/{category.Id}/attributes",
            new CreateCategoryAttributeRequest("strength_class", "فئة المقاومة", "Strength class", "text",
                IsRequired: true, IsMatchingKey: true, SortOrder: 1));
        Assert.Equal(HttpStatusCode.Created, attributeResponse.StatusCode);
        var attribute = await attributeResponse.Content.ReadFromJsonAsync<CategoryAttributeSummary>(WebJson);
        Assert.NotNull(attribute);
        var attributes = await client.GetFromJsonAsync<List<CategoryAttributeSummary>>(
            $"/api/v1/core/material-categories/{category.Id}/attributes", WebJson);
        Assert.Single(attributes!);
        var attributePatch = await client.PatchAsJsonAsync(
            $"/api/v1/core/material-categories/{category.Id}/attributes/{attribute.Id}",
            new UpdateCategoryAttributeRequest("فئة المقاومة", "Strength class", IsRequired: false, SortOrder: 2));
        Assert.Equal(HttpStatusCode.OK, attributePatch.StatusCode);

        // 4. material: the code comes from the MAT series, review is switched on, so a creator without approve waits
        var materialResponse = await client.PostAsJsonAsync("/api/v1/core/materials",
            new CreateMaterialRequest(category.Id, "أسمنت بورتلاندي", "Portland Cement", "kg",
                StandardRef: "EN 197-1", Specs: JsonDocument.Parse("""{"strength_class":"42.5N"}"""),
                DefaultPurchaseUnitCode: "bag"));
        var materialBody = await materialResponse.Content.ReadAsStringAsync();
        Assert.True(materialResponse.StatusCode == HttpStatusCode.Created, materialBody);
        var material = JsonSerializer.Deserialize<MaterialDetail>(materialBody, WebJson);
        Assert.NotNull(material);
        Assert.StartsWith("MAT-", material.Code, StringComparison.Ordinal);
        Assert.Equal("pending_review", material.Status);
        Assert.Equal(10, material.ValidityDays);
        Assert.Equal("42.5N", material.Specs.RootElement.GetProperty("strength_class").GetString());

        var second = await client.PostAsJsonAsync("/api/v1/core/materials",
            new CreateMaterialRequest(category.Id, "حديد", "Rebar", "kg"));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var secondMaterial = await second.Content.ReadFromJsonAsync<MaterialDetail>(WebJson);
        Assert.NotEqual(material.Code, secondMaterial!.Code);

        // 5. approve -> active, approving twice is rejected
        var approve = await approver.PostAsync($"/api/v1/core/materials/{material.Id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        Assert.Equal("active", (await approve.Content.ReadFromJsonAsync<MaterialDetail>(WebJson))!.Status);
        var approveAgain = await approver.PostAsync($"/api/v1/core/materials/{material.Id}/approve", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, approveAgain.StatusCode);
        Assert.Equal(CoreErrorCodes.MaterialInvalidTransition,
            (await approveAgain.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 6. aliases: duplicate after normalisation -> 409, delete -> 204
        var aliasResponse = await client.PostAsJsonAsync($"/api/v1/core/materials/{material.Id}/aliases",
            new AddAliasRequest("اسمنت أسيوط"));
        Assert.Equal(HttpStatusCode.Created, aliasResponse.StatusCode);
        var alias = await aliasResponse.Content.ReadFromJsonAsync<AliasSummary>(WebJson);
        var aliasDuplicate = await client.PostAsJsonAsync($"/api/v1/core/materials/{material.Id}/aliases",
            new AddAliasRequest("أسمنت  أسيوط"));
        Assert.Equal(HttpStatusCode.Conflict, aliasDuplicate.StatusCode);
        Assert.Equal(CoreErrorCodes.AliasConflict,
            (await aliasDuplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 7. read + list
        var get = await client.GetAsync($"/api/v1/core/materials/{material.Id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var detail = await get.Content.ReadFromJsonAsync<MaterialDetail>(WebJson);
        Assert.Equal(ETagHelper.ToETag(detail!.RowVersion), get.Headers.ETag?.Tag);
        Assert.Equal("اسمنت أسيوط", Assert.Single(detail.Aliases).AliasText);

        var listed = await client.GetFromJsonAsync<List<MaterialSummary>>(
            $"/api/v1/core/materials?categoryId={category.Id}&status=active", WebJson);
        Assert.Equal(material.Id, Assert.Single(listed!).Id);
        var searched = await client.GetFromJsonAsync<List<MaterialSummary>>(
            "/api/v1/core/materials?q=%D8%A7%D8%B3%D9%85%D9%86%D8%AA", WebJson);
        Assert.Contains(searched!, m => m.Id == material.Id);

        // PATCH needs If-Match; match and alternatives are reachable over HTTP; merge needs its own permission
        var edit = new UpdateMaterialRequest("أسمنت بورتلاندي", "Portland Cement CEM I",
            Specs: JsonDocument.Parse("""{"strength_class":"42.5N"}"""));
        Assert.Equal(HttpStatusCode.PreconditionRequired,
            (await client.PatchAsJsonAsync($"/api/v1/core/materials/{material.Id}", edit)).StatusCode);
        var editRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/core/materials/{material.Id}")
        { Content = JsonContent.Create(edit) };
        editRequest.Headers.TryAddWithoutValidation("If-Match", get.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(editRequest)).StatusCode);

        var match = await client.PostAsJsonAsync("/api/v1/core/materials/match",
            new MatchMaterialRequest("اسمنت اسيوط"));
        Assert.Equal(HttpStatusCode.OK, match.StatusCode);
        Assert.Equal(material.Id,
            (await match.Content.ReadFromJsonAsync<MaterialMatchResult>(WebJson))!.Candidates[0].MaterialId);

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(
            $"/api/v1/core/materials/{material.Id}/alternatives",
            new AddAlternativeRequest(secondMaterial.Id))).StatusCode);

        var mergeBody = new MergeMaterialRequest(material.Id, "duplicate");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(
            $"/api/v1/core/materials/{secondMaterial.Id}/merge", mergeBody)).StatusCode);

        // 8. deactivate / reactivate
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/core/materials/{material.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/core/materials/{material.Id}/reactivate", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(
            $"/api/v1/core/materials/{material.Id}/aliases/{alias!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(
            $"/api/v1/core/materials/{material.Id}/aliases/{alias.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/core/materials/{Guid.NewGuid()}")).StatusCode);

        // 9. category deactivate blocks new materials
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(
            $"/api/v1/core/material-categories/{category.Id}/deactivate", null)).StatusCode);
        var inactiveCategory = await client.PostAsJsonAsync("/api/v1/core/materials",
            new CreateMaterialRequest(category.Id, "أسمنت", "Cement 2", "kg"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, inactiveCategory.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(
            $"/api/v1/core/material-categories/{category.Id}/reactivate", null)).StatusCode);
        var activeCategories = await client.GetFromJsonAsync<List<MaterialCategorySummary>>(
            "/api/v1/core/material-categories?isActive=true", WebJson);
        Assert.Single(activeCategories!);
    }
}
