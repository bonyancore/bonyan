using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

public sealed class UnitPersistenceTests(CorePostgresFixture fixture)
    : IClassFixture<CorePostgresFixture>
{
    private ServiceProvider BuildAppServiceProvider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext>(_ => new FixedUserContext(Guid.NewGuid()));
        services.AddSingleton<IClock, SystemClock>();
        services.AddLogging();
        services.AddCoreInfrastructure(config);

        return services.BuildServiceProvider();
    }

    private static Unit NewUnit(TenantId tenantId, string code, string dimension = UnitDimensions.Mass,
        string? baseUnitCode = null, decimal? toBaseFactor = null) =>
        Unit.Create(
            Guid.NewGuid(), tenantId, code, $"وحدة {code}", $"Unit {code}", dimension, sortOrder: 1,
            baseUnitCode: baseUnitCode, toBaseFactor: toBaseFactor);

    [DockerFact]
    public async Task Create_Unit_And_ReadBack()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        Guid unitId;

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

            var unit = Unit.Create(
                Guid.NewGuid(), tenantId, "m3", "متر مكعب", "Cubic Metre",
                UnitDimensions.Volume, sortOrder: 3, quantityDecimals: 3,
                symbolAr: "م3", symbolEn: "m³");

            db.Units.Add(unit);
            await db.SaveChangesAsync();
            unitId = unit.Id;
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var saved = await db.Units.SingleAsync(u => u.Id == unitId);

            Assert.Equal("m3", saved.Code);
            Assert.Equal("متر مكعب", saved.NameAr);
            Assert.Equal("Cubic Metre", saved.NameEn);
            Assert.Equal(UnitDimensions.Volume, saved.Dimension);
            Assert.Equal(3, saved.QuantityDecimals);
            Assert.True(saved.IsActive);
            Assert.NotEqual(0u, saved.RowVersion);
        }
    }

    [DockerFact]
    public async Task DuplicateCode_SameTenant_Fails()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.Units.Add(NewUnit(tenantId, "kg"));
            await db.SaveChangesAsync();
        }

        // A fresh context, so the duplicate reaches the database rather than EF's identity map.
        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.Units.Add(NewUnit(tenantId, "kg"));

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal("23505", pgEx.SqlState);
        }
    }

    [DockerFact]
    public async Task SameCode_DifferentTenant_Succeeds()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantA);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.Units.Add(NewUnit(tenantA, "kg"));
            await db.SaveChangesAsync();
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantB);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.Units.Add(NewUnit(tenantB, "kg"));
            await db.SaveChangesAsync();

            Assert.Equal(1, await db.Units.CountAsync(u => u.Code == "kg"));
        }
    }

    [DockerFact]
    public async Task Deactivate_IsActive_False()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        Guid unitId;

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var unit = NewUnit(tenantId, "ea", UnitDimensions.Count);
            db.Units.Add(unit);
            await db.SaveChangesAsync();
            unitId = unit.Id;
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var unit = await db.Units.SingleAsync(u => u.Id == unitId);
            unit.Retire();
            await db.SaveChangesAsync();

            var reloaded = await db.Units.AsNoTracking().SingleAsync(u => u.Id == unitId);
            Assert.False(reloaded.IsActive);
        }
    }

    [DockerFact]
    public async Task Add_Conversion_And_Query()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var materialId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

        db.Units.AddRange(
            NewUnit(tenantId, "kg"),
            NewUnit(tenantId, "bag"));
        await db.SaveChangesAsync();

        var conversion = UnitConversion.Create(
            Guid.NewGuid(), tenantId, "bag", "kg", 50m, UnitConversionKinds.Pack, materialId, "cement bag");
        db.UnitConversions.Add(conversion);
        await db.SaveChangesAsync();

        var loaded = await db.UnitConversions.AsNoTracking().SingleAsync(c => c.Id == conversion.Id);
        Assert.Equal("bag", loaded.FromUnitCode);
        Assert.Equal("kg", loaded.ToUnitCode);
        Assert.Equal(50m, loaded.Factor);
        Assert.Equal(UnitConversionKinds.Pack, loaded.Kind);
        Assert.Equal(materialId, loaded.MaterialId);
    }

    [DockerFact]
    public async Task Duplicate_Conversion_Fails()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

        db.Units.AddRange(NewUnit(tenantId, "kg"), NewUnit(tenantId, "bag"));
        await db.SaveChangesAsync();

        // Two general rows for the same pair: NULLS NOT DISTINCT must reject the second.
        db.UnitConversions.Add(UnitConversion.Create(
            Guid.NewGuid(), tenantId, "bag", "kg", 50m, UnitConversionKinds.Pack));
        await db.SaveChangesAsync();

        db.UnitConversions.Add(UnitConversion.Create(
            Guid.NewGuid(), tenantId, "bag", "kg", 25m, UnitConversionKinds.Pack));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal("23505", pgEx.SqlState);
        Assert.Equal("ux_unit_conversions_pair", pgEx.ConstraintName);
    }

    [DockerFact]
    public async Task RLS_TenantA_Cannot_See_TenantB_Units()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantA);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.Units.Add(NewUnit(tenantA, "a-only"));
            await db.SaveChangesAsync();
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantB);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.Units.Add(NewUnit(tenantB, "b-only"));
            await db.SaveChangesAsync();

            var visible = await db.Units.ToListAsync();
            Assert.All(visible, u => Assert.Equal(tenantB, u.TenantId));
            Assert.DoesNotContain(visible, u => u.Code == "a-only");
        }
    }

    [DockerFact]
    public async Task Migration_AddUnits_Applies_And_RLS_Works()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'core' AND c.relname IN ('units', 'unit_conversions')
                ORDER BY c.relname;
                """;
            await using var reader = await cmd.ExecuteReaderAsync();

            var rows = new List<(string Name, bool Rls, bool ForceRls)>();
            while (await reader.ReadAsync())
            {
                rows.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)));
            }

            Assert.Equal(2, rows.Count);
            Assert.All(rows, r =>
            {
                Assert.True(r.Rls);
                Assert.True(r.ForceRls);
            });
        }
    }

    [DockerFact]
    public async Task UnitService_Convert_CementBagsToTonnes_EndToEnd()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();
        var cementId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<IUnitService>();

        var kg = await service.CreateAsync(actorId, new CreateUnitRequest(
            "kg", "كيلوجرام", "Kilogram", UnitDimensions.Mass, 1));
        Assert.True(kg.IsSuccess, kg.IsFailure ? kg.Error.Message : null);

        var tonne = await service.CreateAsync(actorId, new CreateUnitRequest(
            "t", "طن", "Tonne", UnitDimensions.Mass, 2,
            BaseUnitCode: "kg", ToBaseFactor: 1000m));
        Assert.True(tonne.IsSuccess);

        var bag = await service.CreateAsync(actorId, new CreateUnitRequest(
            "bag", "كيس", "Bag", UnitDimensions.Mass, 3));
        Assert.True(bag.IsSuccess);

        var conversion = await service.AddConversionAsync(actorId, new CreateUnitConversionRequest(
            "bag", "kg", 50m, UnitConversionKinds.Pack, cementId, "cement bag"));
        Assert.True(conversion.IsSuccess);

        // The spec example: 60 t of cement is 1,200 bags.
        // t -> kg uses the shared base factor, kg -> bag is the inverse of the pack row.
        var result = await service.ConvertAsync(new ConvertRequest(60m, "t", "bag", cementId));
        Assert.True(result.IsSuccess);
        Assert.Equal(1200m, result.Value.Result);

        // And the reverse through the adapter port.
        var adapter = scope.ServiceProvider.GetRequiredService<IUnitConverter>();
        var back = await adapter.ConvertAsync(1200m, "bag", "t", cementId);
        Assert.True(back.IsSuccess);
        Assert.Equal(60m, back.Value);
    }

    [DockerFact]
    public async Task UnitService_Deactivate_UnitInUse_Fails()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IUnitService>();

        var created = await service.CreateAsync(actorId, new CreateUnitRequest(
            "m3", "متر مكعب", "Cubic Metre", UnitDimensions.Volume, 1));
        Assert.True(created.IsSuccess);

        // A work package already defaults to this unit.
        var project = Construction.Core.Core.Domain.Projects.Project.Create(
            Guid.NewGuid(), tenantId, "PRJ-UNIT", "مشروع",
            Construction.Core.Core.Domain.Projects.ProjectType.Commercial, "SAR");
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        db.WorkPackages.Add(Construction.Core.Core.Domain.WorkPackages.WorkPackage.Create(
            Guid.NewGuid(), tenantId, project.Id,
            Construction.Core.Core.Domain.Projects.ProjectStatus.Setup,
            Guid.NewGuid(), "WP-UNIT", "بند", "Unit WP",
            Construction.Core.Core.Domain.WorkPackages.ProgressMethod.Quantity,
            isTimeRelated: false, defaultUnitCode: "m3"));
        await db.SaveChangesAsync();

        var deactivate = await service.DeactivateAsync(created.Value.Id);
        Assert.True(deactivate.IsFailure);
        Assert.Equal(CoreErrorCodes.UnitInUse, deactivate.Error.Code);
    }

    [DockerFact]
    public async Task ValidatePrecision_RejectsMoreDecimalsThanTheUnitAllows()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        db.Units.Add(NewUnit(tenantId, "kg"));
        await db.SaveChangesAsync();
        var converter = scope.ServiceProvider.GetRequiredService<IUnitConverter>();

        Assert.True((await converter.ValidatePrecisionAsync(12.50m, "kg")).IsSuccess);
        Assert.Equal(
            CoreErrorCodes.QuantityPrecisionExceeded,
            (await converter.ValidatePrecisionAsync(12.505m, "kg")).Error.Code);
        Assert.Equal(
            CoreErrorCodes.UnitNotFound,
            (await converter.ValidatePrecisionAsync(1m, "nope")).Error.Code);
    }

    private sealed class FixedUserContext(Guid userId) : IUserContext
    {
        public bool IsAuthenticated => true;
        public Guid? UserId => userId;
    }
}
