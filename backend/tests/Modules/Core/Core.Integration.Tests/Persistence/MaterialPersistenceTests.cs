using Construction.Platform.Contracts;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

/// <summary>
/// COR-108-A persistence coverage: the four material tables, row-level security, the alias uniqueness
/// rule (BR-COR-35), specs validation (BR-COR-34) and the <see cref="IMaterialCatalog"/> contract.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MaterialPersistenceTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private static readonly Guid Actor = Guid.NewGuid();

    // The real host: real PLT-206 number series, real tenants, real DI. No fakes.
    private WebApplicationFactory<Program> BuildFactory(bool requireReview = false)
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

    private static async Task<TenantId> NewTenantAsync(IServiceProvider provider)
    {
        var (tenantId, _, _) = await CoreEndToEndHttpTests.SeedTenantUserAsync(provider);
        return TenantId.From(tenantId);
    }

    private static IServiceScope OpenTenantScope(IServiceProvider provider, TenantId tenantId, out CoreDbContext db)
    {
        var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        return scope;
    }

    private static async Task SeedUnitsAsync(IServiceProvider provider, TenantId tenant)
    {
        using var scope = OpenTenantScope(provider, tenant, out var db);
        db.Units.Add(Unit.Create(Guid.CreateVersion7(), tenant, "kg", "كيلوجرام", "Kilogram", UnitDimensions.Mass, 1));
        db.Units.Add(Unit.Create(Guid.CreateVersion7(), tenant, "bag", "شكارة", "Bag", UnitDimensions.Count, 2));
        await db.SaveChangesAsync();
    }

    private static CreateMaterialCategoryRequest CategoryRequest(string code = "CEM", int validityDays = 7)
        => new(code, "أسمنت", "Cement", validityDays, "high", 1);

    private static async Task<MaterialCategorySummary> CreateCategoryAsync(
        IServiceScope scope, string code = "CEM", int validityDays = 7)
    {
        var result = await scope.ServiceProvider.GetRequiredService<IMaterialService>()
            .CreateCategoryAsync(Actor, CategoryRequest(code, validityDays));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private static CreateMaterialRequest MaterialRequest(Guid categoryId, string nameEn = "Portland Cement",
        JsonDocument? specs = null, int? validityOverride = null)
        => new(categoryId, "أسمنت بورتلاندي", nameEn, "kg", SpecTextEn: "42.5N bag", StandardRef: "EN 197-1",
            Specs: specs, DefaultPurchaseUnitCode: "bag", ValidityDaysOverride: validityOverride);

    private static async Task<MaterialDetail> CreateMaterialAsync(IServiceScope scope, Guid categoryId,
        string nameEn = "Portland Cement", JsonDocument? specs = null, int? validityOverride = null)
    {
        var result = await scope.ServiceProvider.GetRequiredService<IMaterialService>()
            .CreateAsync(Actor, MaterialRequest(categoryId, nameEn, specs, validityOverride));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    [DockerFact]
    public async Task Create_Category_And_ReadBack()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);

        Guid id;
        using (var scope = OpenTenantScope(provider, tenant, out _))
            id = (await CreateCategoryAsync(scope, "cem", 5)).Id;

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var read = await db.MaterialCategories.AsNoTracking().SingleAsync(c => c.Id == id);
            Assert.Equal("CEM", read.Code);
            Assert.Equal(5, read.ValidityDays);
            Assert.Equal(VolatilityClass.High, read.VolatilityClass);
            Assert.True(read.IsActive);
            Assert.True(read.IsCustomized);
            Assert.NotEqual(0u, read.RowVersion);
            Assert.Equal(Actor, read.CreatedBy);
        }
    }

    [DockerFact]
    public async Task Create_Material_And_ReadBack()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        Guid id;
        using (var scope = OpenTenantScope(provider, tenant, out _))
        {
            var category = await CreateCategoryAsync(scope);
            var materialService = scope.ServiceProvider.GetRequiredService<IMaterialService>();
            await materialService.AddAttributeAsync(category.Id, Actor,
                new CreateCategoryAttributeRequest("strength_class", "فئة المقاومة", "Strength Class", "text", IsMatchingKey: true));
            await materialService.AddAttributeAsync(category.Id, Actor,
                new CreateCategoryAttributeRequest("bag_kg", "وزن الشيكارة", "Bag Kg", "number", UnitCode: "kg"));
            var specs = JsonDocument.Parse("""{"strength_class":"42.5N","bag_kg":50}""");
            var created = await CreateMaterialAsync(scope, category.Id, specs: specs);
            id = created.Id;
            Assert.StartsWith("MAT-", created.Code, StringComparison.Ordinal);
            Assert.Equal("active", created.Status);
            Assert.Equal(7, created.ValidityDays);
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var read = await db.Materials.AsNoTracking().SingleAsync(m => m.Id == id);
            Assert.Equal("42.5N", read.Specs.RootElement.GetProperty("strength_class").GetString());
            Assert.Equal(50, read.Specs.RootElement.GetProperty("bag_kg").GetInt32());
            Assert.Equal("kg", read.BaseUnitCode);
            Assert.Equal("bag", read.DefaultPurchaseUnitCode);
            Assert.Equal("EN 197-1", read.StandardRef);
            Assert.Contains("portland cement", read.SearchText, StringComparison.Ordinal);
            Assert.Contains("42 5n", read.SearchText, StringComparison.Ordinal);

            var detail = await scope.ServiceProvider.GetRequiredService<IMaterialService>().GetAsync(id);
            Assert.True(detail.IsSuccess);
            Assert.Equal(id, detail.Value.Id);
            Assert.Empty(detail.Value.Aliases);
        }
    }

    [DockerFact]
    public async Task Create_Material_Respects_RequireReview_And_Approve()
    {
        await using var factory = BuildFactory(requireReview: true);
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);
        var material = await CreateMaterialAsync(scope, category.Id);
        Assert.Equal("pending_review", material.Status);

        var approved = await service.ApproveAsync(material.Id);
        Assert.True(approved.IsSuccess);
        Assert.Equal("active", approved.Value.Status);

        var again = await service.ApproveAsync(material.Id);
        Assert.True(again.IsFailure);
        Assert.Equal("core.material_invalid_transition", again.Error.Code);
    }

    [DockerFact]
    public async Task Create_Material_Validates_Specs_Against_The_Category_Schema()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);

        var grade = await service.AddAttributeAsync(category.Id, Actor, new CreateCategoryAttributeRequest(
            "grade", "الدرجة", "Grade", "enum", IsRequired: true, IsMatchingKey: true, SortOrder: 1,
            EnumValues: JsonDocument.Parse("""[{"value":"42.5N","name_ar":"٤٢٫٥","name_en":"42.5N"}]""")));
        Assert.True(grade.IsSuccess, grade.IsFailure ? grade.Error.Code : null);
        var weight = await service.AddAttributeAsync(category.Id, Actor, new CreateCategoryAttributeRequest(
            "bag_kg", "وزن الشكارة", "Bag weight", "number", UnitCode: "kg", SortOrder: 2));
        Assert.True(weight.IsSuccess, weight.IsFailure ? weight.Error.Code : null);

        // missing required spec
        var missing = await service.CreateAsync(Actor, MaterialRequest(category.Id));
        Assert.True(missing.IsFailure);
        Assert.Equal("core.material_spec_invalid", missing.Error.Code);

        // value outside the enum
        var badEnum = await service.CreateAsync(Actor, MaterialRequest(category.Id, specs: JsonDocument.Parse("""{"grade":"52.5R"}""")));
        Assert.Equal("core.material_spec_invalid", badEnum.Error.Code);

        // wrong data type for an optional spec
        var badType = await service.CreateAsync(Actor, MaterialRequest(category.Id,
            specs: JsonDocument.Parse("""{"grade":"42.5N","bag_kg":"fifty"}""")));
        Assert.Equal("core.material_spec_invalid", badType.Error.Code);

        var ok = await service.CreateAsync(Actor, MaterialRequest(category.Id,
            specs: JsonDocument.Parse("""{"grade":"42.5N","bag_kg":50}""")));
        Assert.True(ok.IsSuccess, ok.IsFailure ? ok.Error.Code : null);

        var attributes = await service.ListAttributesAsync(category.Id);
        Assert.Equal(["grade", "bag_kg"], attributes.Value.Select(a => a.AttrKey).ToArray());

        var duplicate = await service.AddAttributeAsync(category.Id, Actor, new CreateCategoryAttributeRequest(
            "grade", "الدرجة", "Grade", "text"));
        Assert.Equal("core.material_attribute_duplicate", duplicate.Error.Code);
    }

    [DockerFact]
    public async Task Create_Material_Fails_For_Unknown_Unit_And_Inactive_Category()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);

        var badUnit = await service.CreateAsync(Actor, MaterialRequest(category.Id) with { BaseUnitCode = "zzz" });
        Assert.Equal("core.unit_not_found", badUnit.Error.Code);

        var unknownCategory = await service.CreateAsync(Actor, MaterialRequest(Guid.NewGuid()));
        Assert.Equal("core.material_category_not_found", unknownCategory.Error.Code);

        Assert.True((await service.DeactivateCategoryAsync(category.Id)).IsSuccess);
        var inactive = await service.CreateAsync(Actor, MaterialRequest(category.Id));
        Assert.Equal("core.material_category_inactive", inactive.Error.Code);
    }

    [DockerFact]
    public async Task DuplicateCode_SameTenant_Fails()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using (var scope = OpenTenantScope(provider, tenant, out _))
        {
            var category = await CreateCategoryAsync(scope);
            var duplicateCategory = await scope.ServiceProvider.GetRequiredService<IMaterialService>()
                .CreateCategoryAsync(Actor, CategoryRequest("cem"));
            Assert.True(duplicateCategory.IsFailure);
            Assert.Equal("core.material_category_code_duplicate", duplicateCategory.Error.Code);

            var categoryId = category.Id;
            using var dbScope = OpenTenantScope(provider, tenant, out var db);
            db.Materials.Add(Material.Create(Guid.CreateVersion7(), tenant, "MAT-DUP-1", categoryId,
                "أ", "A", "kg", "a", false));
            await db.SaveChangesAsync();
        }

        using var second = OpenTenantScope(provider, tenant, out var db2);
        var categoryIdAgain = (await db2.MaterialCategories.AsNoTracking().SingleAsync()).Id;
        db2.Materials.Add(Material.Create(Guid.CreateVersion7(), tenant, "MAT-DUP-1", categoryIdAgain,
            "ب", "B", "kg", "b", false));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
        Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }

    [DockerFact]
    public async Task AddAlias_Duplicate_Fails()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);
        var material = await CreateMaterialAsync(scope, category.Id);

        var first = await service.AddAliasAsync(material.Id, Actor, new AddAliasRequest("حديد عز"));
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);

        // same text after normalisation (alef variant, punctuation, spacing, case)
        var again = await service.AddAliasAsync(material.Id, Actor, new AddAliasRequest("  حديد - عز "));
        Assert.True(again.IsFailure);
        Assert.Equal("core.alias_conflict", again.Error.Code);

        var blank = await service.AddAliasAsync(material.Id, Actor, new AddAliasRequest("  "));
        Assert.Equal("core.material_alias_invalid", blank.Error.Code);
    }

    [DockerFact]
    public async Task AddAlias_SameText_DifferentSupplier_Succeeds()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        var supplierA = Guid.CreateVersion7();
        var supplierB = Guid.CreateVersion7();
        using (var seed = OpenTenantScope(provider, tenant, out var db))
        {
            foreach (var (id, no) in new[] { (supplierA, "PTY-AL-A"), (supplierB, "PTY-AL-B") })
                db.Parties.Add(Party.Create(id, tenant, no, PartyKind.Company, no.ToLowerInvariant(), "EG", false, nameEn: no));
            await db.SaveChangesAsync();
        }

        using var scope = OpenTenantScope(provider, tenant, out _);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);
        var material = await CreateMaterialAsync(scope, category.Id);

        Assert.True((await service.AddAliasAsync(material.Id, Actor, new AddAliasRequest("Ezz Steel"))).IsSuccess);
        Assert.True((await service.AddAliasAsync(material.Id, Actor, new AddAliasRequest("Ezz Steel", supplierA))).IsSuccess);
        Assert.True((await service.AddAliasAsync(material.Id, Actor, new AddAliasRequest("Ezz Steel", supplierB))).IsSuccess);

        var sameSupplier = await service.AddAliasAsync(material.Id, Actor, new AddAliasRequest("ezz steel", supplierA));
        Assert.Equal("core.alias_conflict", sameSupplier.Error.Code);

        var unknownSupplier = await service.AddAliasAsync(material.Id, Actor, new AddAliasRequest("Other", Guid.NewGuid()));
        Assert.Equal("core.party_not_found", unknownSupplier.Error.Code);

        var detail = await service.GetAsync(material.Id);
        Assert.Equal(3, detail.Value.Aliases.Count);

        var removed = await service.DeleteAliasAsync(material.Id, detail.Value.Aliases[0].Id);
        Assert.True(removed.IsSuccess);
        Assert.Equal(2, (await service.GetAsync(material.Id)).Value.Aliases.Count);
        Assert.Equal("core.alias_not_found", (await service.DeleteAliasAsync(material.Id, Guid.NewGuid())).Error.Code);
    }

    [DockerFact]
    public async Task The_Alias_Unique_Index_Treats_A_Null_Supplier_As_A_Value()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out var db);
        var category = await CreateCategoryAsync(scope);
        var material = await CreateMaterialAsync(scope, category.Id);

        // bypass the service check: the database itself must reject the second global alias
        db.MaterialAliases.Add(MaterialAlias.Create(Guid.CreateVersion7(), tenant, material.Id, "Rebar", "rebar"));
        await db.SaveChangesAsync();
        db.MaterialAliases.Add(MaterialAlias.Create(Guid.CreateVersion7(), tenant, material.Id, "REBAR", "rebar"));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }

    [DockerFact]
    public async Task List_Filters_By_Category_Status_And_Free_Text()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var cement = await CreateCategoryAsync(scope, "CEM", 7);
        var steel = await CreateCategoryAsync(scope, "STL", 3);
        var cementMat = await CreateMaterialAsync(scope, cement.Id, "Portland Cement");
        var steelMat = await CreateMaterialAsync(scope, steel.Id, "Rebar 16mm");
        Assert.True((await service.DeactivateAsync(steelMat.Id)).IsSuccess);

        var byCategory = await service.ListAsync(categoryId: cement.Id);
        Assert.Equal(cementMat.Id, Assert.Single(byCategory.Value).Id);

        var byStatus = await service.ListAsync(status: "inactive");
        var inactive = Assert.Single(byStatus.Value);
        Assert.Equal(steelMat.Id, inactive.Id);
        Assert.Equal(3, inactive.ValidityDays);

        var byText = await service.ListAsync(q: "rebar");
        Assert.Equal(steelMat.Id, Assert.Single(byText.Value).Id);
        var byArabic = await service.ListAsync(q: "اسمنت");
        Assert.Equal(2, byArabic.Value.Count); // both share the same Arabic name in this fixture

        Assert.Equal("core.material_status_invalid", (await service.ListAsync(status: "bogus")).Error.Code);
    }

    [DockerFact]
    public async Task RLS_TenantA_Cannot_See_TenantB_Materials()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenantA = await NewTenantAsync(provider);
        var tenantB = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenantA);
        await SeedUnitsAsync(provider, tenantB);

        Guid materialA;
        using (var scope = OpenTenantScope(provider, tenantA, out _))
        {
            var category = await CreateCategoryAsync(scope);
            var material = await CreateMaterialAsync(scope, category.Id);
            materialA = material.Id;
            await scope.ServiceProvider.GetRequiredService<IMaterialService>()
                .AddAliasAsync(material.Id, Actor, new AddAliasRequest("Tenant A alias"));
        }

        using var scopeB = OpenTenantScope(provider, tenantB, out var dbB);
        Assert.Empty(await dbB.MaterialCategories.AsNoTracking().ToListAsync());
        Assert.Empty(await dbB.Materials.AsNoTracking().ToListAsync());
        Assert.Empty(await dbB.MaterialAliases.AsNoTracking().ToListAsync());
        Assert.Empty(await dbB.MaterialCategoryAttributes.AsNoTracking().ToListAsync());

        var read = await scopeB.ServiceProvider.GetRequiredService<IMaterialService>().GetAsync(materialA);
        Assert.Equal("core.material_not_found", read.Error.Code);
    }

    [DockerFact]
    public async Task IMaterialCatalog_ValidateActive_Succeeds_For_An_Active_Material()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var category = await CreateCategoryAsync(scope, validityDays: 9);
        var material = await CreateMaterialAsync(scope, category.Id);
        var catalog = scope.ServiceProvider.GetRequiredService<IMaterialCatalog>();

        var result = await catalog.ValidateActiveAsync(material.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(material.Code, result.Value.Code);
        Assert.Equal("kg", result.Value.BaseUnitCode);
        Assert.Equal("bag", result.Value.DefaultPurchaseUnitCode);
        Assert.Equal(9, result.Value.ValidityDays);
        Assert.True(await catalog.ExistsAsync(material.Id));
        Assert.False(await catalog.ExistsAsync(Guid.NewGuid()));
        Assert.Equal("core.material_not_found", (await catalog.ValidateActiveAsync(Guid.NewGuid())).Error.Code);
    }

    [DockerFact]
    public async Task IMaterialCatalog_ValidateActive_Inactive_Fails()
    {
        await using var factory = BuildFactory(requireReview: true);
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var catalog = scope.ServiceProvider.GetRequiredService<IMaterialCatalog>();
        var category = await CreateCategoryAsync(scope);
        var material = await CreateMaterialAsync(scope, category.Id);

        // pending_review is not usable yet
        Assert.Equal("core.material_inactive", (await catalog.ValidateActiveAsync(material.Id)).Error.Code);

        await service.ApproveAsync(material.Id);
        Assert.True((await catalog.ValidateActiveAsync(material.Id)).IsSuccess);

        await service.DeactivateAsync(material.Id);
        var result = await catalog.ValidateActiveAsync(material.Id);
        Assert.True(result.IsFailure);
        Assert.Equal("core.material_inactive", result.Error.Code);
    }

    [DockerFact]
    public async Task IMaterialCatalog_GetValidityDays_Override_Wins()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var category = await CreateCategoryAsync(scope, validityDays: 14);
        var plain = await CreateMaterialAsync(scope, category.Id, "Plain");
        var overridden = await CreateMaterialAsync(scope, category.Id, "Overridden", validityOverride: 2);
        var catalog = scope.ServiceProvider.GetRequiredService<IMaterialCatalog>();

        Assert.Equal(14, await catalog.GetValidityDaysAsync(plain.Id));
        Assert.Equal(2, await catalog.GetValidityDaysAsync(overridden.Id));
        Assert.Equal(7, await catalog.GetValidityDaysAsync(Guid.NewGuid()));
    }

    [DockerFact]
    public async Task Category_Update_Requires_The_Current_RowVersion()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);

        var stale = await service.UpdateCategoryAsync(category.Id, Actor,
            new UpdateMaterialCategoryRequest("أسمنت", "Cement", 10, 1), expectedRowVersion: category.RowVersion + 99);
        Assert.Equal("concurrency.precondition_failed", stale.Error.Code);

        var ok = await service.UpdateCategoryAsync(category.Id, Actor,
            new UpdateMaterialCategoryRequest("أسمنت", "Cement", 10, 1), expectedRowVersion: category.RowVersion);
        Assert.True(ok.IsSuccess, ok.IsFailure ? ok.Error.Code : null);
        Assert.Equal(10, ok.Value.ValidityDays);

        var invalid = await service.UpdateCategoryAsync(category.Id, Actor,
            new UpdateMaterialCategoryRequest("أسمنت", "Cement", 0, 1));
        Assert.Equal("core.material_validity_invalid", invalid.Error.Code);
    }

    [DockerFact]
    public async Task Update_Changes_Fields_And_Publishes_Events()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out var db);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);
        var material = await CreateMaterialAsync(scope, category.Id);

        var updated = await service.UpdateAsync(material.Id, Actor,
            new UpdateMaterialRequest("أسمنت معدل", "Portland Cement", ValidityDaysOverride: 3),
            material.RowVersion);
        Assert.True(updated.IsSuccess, updated.IsFailure ? updated.Error.Code : null);
        Assert.Equal(3, updated.Value.ValidityDays);

        var stale = await service.UpdateAsync(material.Id, Actor,
            new UpdateMaterialRequest("x", "y"), material.RowVersion);
        Assert.Equal("concurrency.precondition_failed", stale.Error.Code);

        var types = await db.Set<OutboxMessage>().AsNoTracking()
            .Where(o => o.TenantId == tenant.Value && o.AggregateId == material.Id)
            .Select(o => o.Type).ToListAsync();
        Assert.Contains("core.material.created.v1", types);
        Assert.Contains("core.material.updated.v1", types);
    }

    [DockerFact]
    public async Task Merge_Repoints_Aliases_And_Alternatives_And_Redirects()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out var db);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);
        var from = await CreateMaterialAsync(scope, category.Id, "Cement Old");
        var to = await CreateMaterialAsync(scope, category.Id, "Cement New");
        var other = await CreateMaterialAsync(scope, category.Id, "White Cement");
        Assert.NotEmpty(to.Warnings!);

        Assert.True((await service.AddAliasAsync(from.Id, Actor,
            new AddAliasRequest("OPC", Language: "en", AliasKind: "abbreviation"))).IsSuccess);
        Assert.True((await service.AddAlternativeAsync(from.Id, Actor, new AddAlternativeRequest(other.Id))).IsSuccess);
        Assert.True((await service.AddAlternativeAsync(from.Id, Actor, new AddAlternativeRequest(to.Id))).IsSuccess);
        var self = await service.AddAlternativeAsync(from.Id, Actor, new AddAlternativeRequest(from.Id));
        Assert.Equal("core.material_alternative_invalid", self.Error.Code);
        db.ChangeTracker.Clear();

        var merged = await service.MergeAsync(from.Id, Actor, new MergeMaterialRequest(to.Id, "duplicate"));
        Assert.True(merged.IsSuccess, merged.IsFailure ? merged.Error.Code : null);
        Assert.Contains(merged.Value.Aliases, a => a.AliasText == "OPC" && a.AliasKind == "abbreviation");
        Assert.Contains(merged.Value.Aliases, a => a.AliasText == "Cement Old");
        Assert.Equal(other.Id, Assert.Single(merged.Value.Alternatives).MaterialId);

        var source = await service.GetAsync(from.Id);
        Assert.Equal("merged", source.Value.Status);
        Assert.Equal(to.Id, source.Value.MergedIntoId);
        var catalog = scope.ServiceProvider.GetRequiredService<IMaterialCatalog>();
        Assert.Equal(to.Id, await catalog.ResolveAsync(from.Id));

        var again = await service.MergeAsync(from.Id, Actor, new MergeMaterialRequest(to.Id, "again"));
        Assert.Equal("core.material_merge_invalid", again.Error.Code);

        var log = await db.MergeLogs.AsNoTracking().SingleAsync(l => l.FromId == from.Id);
        Assert.Equal("material", log.EntityType);
        Assert.Equal(log.Id, merged.Value.MergeLogId);
        db.ChangeTracker.Clear();

        var undone = await service.UndoMergeAsync(log.Id, Actor, new UndoMaterialMergeRequest("not the same"));
        Assert.True(undone.IsSuccess, undone.IsFailure ? undone.Error.Code : null);
        Assert.Equal("active", undone.Value.Status);
        Assert.Null(undone.Value.MergedIntoId);
        Assert.Equal("OPC", Assert.Single(undone.Value.Aliases).AliasText);
        Assert.Equal(
            new[] { other.Id, to.Id }.Order(),
            undone.Value.Alternatives.Select(a => a.MaterialId).Order());
        var target = await service.GetAsync(to.Id);
        Assert.Empty(target.Value.Aliases);
        Assert.Equal(from.Id, Assert.Single(target.Value.Alternatives).MaterialId);

        var twice = await service.UndoMergeAsync(log.Id, Actor, new UndoMaterialMergeRequest("again"));
        Assert.Equal("core.merge_undo_unavailable", twice.Error.Code);
    }

    [DockerFact]
    public async Task Match_Scores_Alias_Category_And_Excludes_Inactive()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out var db);
        var service = scope.ServiceProvider.GetRequiredService<IMaterialService>();
        var category = await CreateCategoryAsync(scope);
        var cement = await CreateMaterialAsync(scope, category.Id, "Portland Cement");
        var inactive = await CreateMaterialAsync(scope, category.Id, "Portland Cement Retired");
        Assert.True((await service.DeactivateAsync(inactive.Id)).IsSuccess);
        Assert.True((await service.AddAliasAsync(cement.Id, Actor, new AddAliasRequest("اسمنت ٥٠ كيلو"))).IsSuccess);
        db.ChangeTracker.Clear();

        var match = await service.MatchAsync(new MatchMaterialRequest("أسمنت 50 كيلو", "cement"));
        Assert.True(match.IsSuccess, match.IsFailure ? match.Error.Code : null);
        var top = match.Value.Candidates[0];
        Assert.Equal(cement.Id, top.MaterialId);
        Assert.Contains("alias_global", top.Reasons);
        Assert.Contains("category_hint", top.Reasons);
        Assert.True(top.Score >= 0.40m);
        Assert.DoesNotContain(match.Value.Candidates, c => c.MaterialId == inactive.Id);

        var empty = await service.MatchAsync(new MatchMaterialRequest("  "));
        Assert.Equal("core.material_match_text_required", empty.Error.Code);
    }

    [DockerFact]
    public async Task Import_Handler_Validates_And_Commits_Rows()
    {
        await using var factory = BuildFactory();
        var provider = factory.Services;
        var tenant = await NewTenantAsync(provider);
        await SeedUnitsAsync(provider, tenant);

        using var scope = OpenTenantScope(provider, tenant, out var db);
        await CreateCategoryAsync(scope);
        var handler = scope.ServiceProvider.GetServices<IImportTypeHandler>().Single(h => h.Code == "core.materials");
        var context = new ImportContext(tenant, Actor, null, ImportMode.AllOrNothing, null);

        static ImportRowInput Row(int no, string category, string unit) => new(
            no,
            new Dictionary<string, string?>
            {
                ["categoryCode"] = category,
                ["nameAr"] = "رمل",
                ["nameEn"] = "Sand",
                ["baseUnitCode"] = unit
            },
            new Dictionary<string, object?>());

        var checkedRows = await handler.ValidateAsync([Row(2, "CEM", "kg"), Row(3, "NOPE", "ton")], context);
        Assert.DoesNotContain(checkedRows.Issues, i => i.RowNo == 2);
        Assert.Contains(checkedRows.Issues, i => i.RowNo == 3 && i.Code == "core.material_category_not_found");
        Assert.Contains(checkedRows.Issues, i => i.RowNo == 3 && i.Code == "core.unit_not_found");

        IReadOnlyList<Guid> ids;
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            ids = await handler.CommitChunkAsync(
                // At commit Platform hands the parsed values back as read from jsonb.
                [Row(2, "CEM", "kg") with
                {
                    Parsed = new Dictionary<string, object?>
                    {
                        ["validityDays"] = JsonSerializer.SerializeToElement(5)
                    }
                }],
                context, db.Database.GetDbConnection(), tx.GetDbTransaction());
            await tx.CommitAsync();
        }

        var imported = await db.Materials.AsNoTracking().SingleAsync(m => m.Id == ids[0]);
        Assert.StartsWith("MAT-", imported.Code, StringComparison.Ordinal);
        Assert.Equal(MaterialStatus.Active, imported.Status);
        Assert.Equal(5, imported.ValidityDaysOverride);
    }

    [DockerFact]
    public async Task Migration_AddMaterials_Applies_And_RLS_Works()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'core'
              AND c.relname IN ('material_categories','material_category_attributes','materials','material_aliases','material_alternatives','material_merge_journal')
            ORDER BY c.relname
            """;
        var rows = new List<(string Table, bool Enabled, bool Forced)>();
        await using (var reader = await cmd.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                rows.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)));

        Assert.Equal(6, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.True(r.Enabled, $"{r.Table} must have row level security enabled.");
            Assert.True(r.Forced, $"{r.Table} must force row level security.");
        });
    }

    [DockerFact]
    public async Task Migration_AddMaterials_Creates_The_Search_And_Alias_Indexes()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT indexname, indexdef FROM pg_indexes
            WHERE schemaname = 'core' AND tablename IN ('materials','material_aliases')
            """;
        var indexes = new Dictionary<string, string>();
        await using (var reader = await cmd.ExecuteReaderAsync())
            while (await reader.ReadAsync()) indexes[reader.GetString(0)] = reader.GetString(1);

        Assert.Contains("gin_trgm_ops", indexes["ix_materials_search_text_trgm"], StringComparison.Ordinal);
        Assert.Contains("COALESCE(supplier_party_id", indexes["ux_material_aliases_normalized"], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ix_materials_category_status", indexes.Keys);
        Assert.Contains("ix_materials_merged_into", indexes.Keys);
        Assert.Contains("ix_material_aliases_material", indexes.Keys);
        Assert.Contains("ux_materials_tenant_code", indexes.Keys);
    }
}
