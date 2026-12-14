using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Domain.Units;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Construction.Core.Integration.Tests;

[Trait("Category", "Integration")]
public sealed class UnitEndToEndHttpTests(CoreHttpPostgresFixture fixture)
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
    public async Task OpenApi_IncludesUnitAndConversionRoutes()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"/api/v1/core/units\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/units/{id}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/units/convert\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/unit-conversions\"", json, StringComparison.Ordinal);
    }

    [DockerFact]
    public async Task Units_RequirePermission()
    {
        await using var factory = CreateFactory();

        var unauthClient = factory.CreateClient();
        var unauthResponse = await unauthClient.GetAsync("/api/v1/core/units");
        var unauthBody = await unauthResponse.Content.ReadAsStringAsync();
        Assert.True(
            unauthResponse.StatusCode == HttpStatusCode.Unauthorized,
            $"Expected 401 but got {(int)unauthResponse.StatusCode}: {unauthBody}");

        // A token carrying only the view permission cannot create a unit.
        var (_, _, viewOnlyToken) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.UnitView);
        var viewOnlyClient = factory.CreateClient();
        viewOnlyClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", viewOnlyToken);

        var forbidden = await viewOnlyClient.PostAsJsonAsync(
            "/api/v1/core/units",
            new CreateUnitRequest("kg", "كيلوجرام", "Kilogram", UnitDimensions.Mass, 1));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [DockerFact]
    public async Task Units_FullHttpFlow_CreateConvertDeactivate()
    {
        await using var factory = CreateFactory();
        var (_, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.UnitView,
            CorePermissions.UnitManage);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Create the base unit -> 201 with an ETag
        var kgResponse = await client.PostAsJsonAsync(
            "/api/v1/core/units",
            new CreateUnitRequest("kg", "كيلوجرام", "Kilogram", UnitDimensions.Mass, 1));
        Assert.Equal(HttpStatusCode.Created, kgResponse.StatusCode);
        var kg = await kgResponse.Content.ReadFromJsonAsync<UnitSummary>();
        Assert.NotNull(kg);
        Assert.Equal("kg", kg.Code);
        Assert.True(kg.IsActive);
        Assert.Equal(ETagHelper.ToETag(kg.RowVersion), kgResponse.Headers.ETag?.Tag);

        // 2. Create a derived unit pointing at it
        var tonneResponse = await client.PostAsJsonAsync(
            "/api/v1/core/units",
            new CreateUnitRequest(
                "t", "طن", "Tonne", UnitDimensions.Mass, 2,
                BaseUnitCode: "kg", ToBaseFactor: 1000m));
        Assert.Equal(HttpStatusCode.Created, tonneResponse.StatusCode);
        var tonne = await tonneResponse.Content.ReadFromJsonAsync<UnitSummary>();
        Assert.NotNull(tonne);
        Assert.Equal("kg", tonne.BaseUnitCode);
        Assert.Equal(1000m, tonne.ToBaseFactor);

        // 3. A duplicate code is a 409 conflict
        var duplicateResponse = await client.PostAsJsonAsync(
            "/api/v1/core/units",
            new CreateUnitRequest("KG", "كيلوجرام", "Kilogram", UnitDimensions.Mass, 1));
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);
        var duplicateProblem = await duplicateResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(CoreErrorCodes.UnitCodeDuplicate, duplicateProblem.GetProperty("code").GetString());

        // 4. Convert through the calculator endpoint
        var convertResponse = await client.PostAsJsonAsync(
            "/api/v1/core/units/convert",
            new ConvertRequest(2.5m, "t", "kg"));
        Assert.Equal(HttpStatusCode.OK, convertResponse.StatusCode);
        var converted = await convertResponse.Content.ReadFromJsonAsync<ConvertResult>();
        Assert.NotNull(converted);
        Assert.Equal(2500m, converted.Result);

        // 5. A conversion to a unit that does not exist is a validation problem
        var noPathResponse = await client.PostAsJsonAsync(
            "/api/v1/core/units/convert",
            new ConvertRequest(1m, "kg", "m3"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noPathResponse.StatusCode);
        var noPathProblem = await noPathResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            CoreErrorCodes.UnitNotFound,
            noPathProblem.GetProperty("code").GetString());

        // 6. List filtered by dimension
        var listResponse = await client.GetAsync($"/api/v1/core/units?dimension={UnitDimensions.Mass}");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listed = await listResponse.Content.ReadFromJsonAsync<List<UnitSummary>>();
        Assert.NotNull(listed);
        Assert.Contains(listed, u => u.Code == "kg");
        Assert.Contains(listed, u => u.Code == "t");

        // 7. PATCH without If-Match is rejected
        var patchWithoutIfMatch = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/core/units/{tonne.Id}")
        {
            Content = JsonContent.Create(new UpdateUnitRequest("طن متري", "Metric Tonne", 2))
        };
        var missingIfMatch = await client.SendAsync(patchWithoutIfMatch);
        Assert.Equal(HttpStatusCode.PreconditionRequired, missingIfMatch.StatusCode);

        // 8. PATCH with the current ETag succeeds and rotates it
        var patchRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/core/units/{tonne.Id}")
        {
            Content = JsonContent.Create(new UpdateUnitRequest("طن متري", "Metric Tonne", 2))
        };
        patchRequest.Headers.TryAddWithoutValidation("If-Match", tonneResponse.Headers.ETag!.Tag);
        var patchResponse = await client.SendAsync(patchRequest);
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);
        var patched = await patchResponse.Content.ReadFromJsonAsync<UnitSummary>();
        Assert.NotNull(patched);
        Assert.Equal("Metric Tonne", patched.NameEn);
        Assert.NotEqual(tonneResponse.Headers.ETag!.Tag, patchResponse.Headers.ETag?.Tag);

        // 9. Deactivate the derived unit -> 200, is_active false
        var deactivateResponse = await client.PostAsync(
            $"/api/v1/core/units/{tonne.Id}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, deactivateResponse.StatusCode);
        var deactivated = await deactivateResponse.Content.ReadFromJsonAsync<UnitSummary>();
        Assert.NotNull(deactivated);
        Assert.False(deactivated.IsActive);

        // 10. Reactivate -> 200, is_active true
        var reactivateResponse = await client.PostAsync(
            $"/api/v1/core/units/{tonne.Id}/reactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, reactivateResponse.StatusCode);
        var reactivated = await reactivateResponse.Content.ReadFromJsonAsync<UnitSummary>();
        Assert.NotNull(reactivated);
        Assert.True(reactivated.IsActive);
    }

    [DockerFact]
    public async Task UnitConversions_HttpFlow_AddListAndDelete()
    {
        await using var factory = CreateFactory();
        var (_, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services,
            CorePermissions.UnitView,
            CorePermissions.UnitManage);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        await client.PostAsJsonAsync(
            "/api/v1/core/units",
            new CreateUnitRequest("kg", "كيلوجرام", "Kilogram", UnitDimensions.Mass, 1));
        await client.PostAsJsonAsync(
            "/api/v1/core/units",
            new CreateUnitRequest("bag", "كيس", "Bag", UnitDimensions.Mass, 2));

        var materialId = Guid.NewGuid();

        var createResponse = await client.PostAsJsonAsync(
            "/api/v1/core/unit-conversions",
            new CreateUnitConversionRequest("bag", "kg", 50m, UnitConversionKinds.Pack, materialId, "cement bag"));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<UnitConversionSummary>();
        Assert.NotNull(created);
        Assert.Equal(50m, created.Factor);
        Assert.Equal(UnitConversionKinds.Pack, created.Kind);

        // The same pair and material scope is a conflict
        var duplicateResponse = await client.PostAsJsonAsync(
            "/api/v1/core/unit-conversions",
            new CreateUnitConversionRequest("bag", "kg", 25m, UnitConversionKinds.Pack, materialId));
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);

        // A conversion to an unknown unit is a validation problem
        var unknownUnitResponse = await client.PostAsJsonAsync(
            "/api/v1/core/unit-conversions",
            new CreateUnitConversionRequest("bag", "parsec", 1m, UnitConversionKinds.Cross));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknownUnitResponse.StatusCode);

        var listResponse = await client.GetAsync("/api/v1/core/unit-conversions?fromUnitCode=bag");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listed = await listResponse.Content.ReadFromJsonAsync<List<UnitConversionSummary>>();
        Assert.NotNull(listed);
        Assert.Single(listed);

        var patchRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/core/unit-conversions/{created.Id}")
        {
            Content = JsonContent.Create(new UpdateUnitConversionRequest(25m, "half bag"))
        };
        patchRequest.Headers.TryAddWithoutValidation("If-Match", createResponse.Headers.ETag?.Tag ?? $"\"{created.RowVersion}\"");
        var patchResponse = await client.SendAsync(patchRequest);
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);
        var updated = await patchResponse.Content.ReadFromJsonAsync<UnitConversionSummary>();
        Assert.NotNull(updated);
        Assert.Equal(25m, updated.Factor);
        Assert.Equal("half bag", updated.Note);

        var deleteResponse = await client.DeleteAsync($"/api/v1/core/unit-conversions/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var afterDelete = await client.GetAsync("/api/v1/core/unit-conversions?fromUnitCode=bag");
        var remaining = await afterDelete.Content.ReadFromJsonAsync<List<UnitConversionSummary>>();
        Assert.NotNull(remaining);
        Assert.Empty(remaining);
    }
}
