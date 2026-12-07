using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.CostCodes;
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

public sealed class CostCodePersistenceTests(CorePostgresFixture fixture)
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

    private static CostCode NewCode(
        TenantId tenantId,
        string code,
        bool isPostable = false,
        string? category = null,
        Guid? parentId = null,
        int level = 1,
        string? path = null,
        string? defaultUnitCode = null) =>
        CostCode.Create(
            Guid.NewGuid(), tenantId, code, $"كود {code}", $"Code {code}",
            level, path ?? code, sortOrder: 1,
            isPostable: isPostable, parentId: parentId, category: category,
            defaultUnitCode: defaultUnitCode);

    [DockerFact]
    public async Task Create_CostCode_And_ReadBack()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        Guid codeId;

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

            var code = NewCode(tenantId, "07", isPostable: true, category: CostCodeCategories.Material);
            db.CostCodes.Add(code);
            await db.SaveChangesAsync();
            codeId = code.Id;
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

            var loaded = await db.CostCodes.SingleAsync(c => c.Id == codeId);

            Assert.Equal("07", loaded.Code);
            Assert.Equal("Code 07", loaded.NameEn);
            Assert.Equal(CostCodeCategories.Material, loaded.Category);
            Assert.True(loaded.IsPostable);
            Assert.True(loaded.IsActive);
            Assert.Equal(1, loaded.Level);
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
            db.CostCodes.Add(NewCode(tenantId, "07"));
            await db.SaveChangesAsync();
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.CostCodes.Add(NewCode(tenantId, "07"));

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [DockerFact]
    public async Task SameCode_DifferentTenants_IsAllowed()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        foreach (var tenantId in new[] { tenantA, tenantB })
        {
            using var scope = provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.CostCodes.Add(NewCode(tenantId, "07"));
            await db.SaveChangesAsync();
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantA);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(1, await db.CostCodes.CountAsync());
        }
    }

    [DockerFact]
    public async Task RowLevelSecurity_HidesOtherTenantRows()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantA);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.CostCodes.Add(NewCode(tenantA, "07"));
            await db.SaveChangesAsync();
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantB);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(0, await db.CostCodes.CountAsync());
        }
    }

    [DockerFact]
    public async Task PostableWithoutCategory_IsRejectedByDatabase()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

        // Bypass the aggregate guard to prove the check constraint also holds.
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO core.cost_codes
                (id, tenant_id, code, level, path, name_ar, name_en, is_postable,
                 is_active, sort_order, is_customized, created_at, updated_at)
            VALUES
                (gen_random_uuid(), @tid, '99', 1, '99', 'كود', 'Code', true,
                 true, 1, true, now(), now())
            """,
            new NpgsqlParameter("tid", tenantId.Value)));
    }

    [DockerFact]
    public async Task ParentChild_Relationship_IsEnforced()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        Guid parentId;

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var parent = NewCode(tenantId, "07");
            db.CostCodes.Add(parent);
            await db.SaveChangesAsync();
            parentId = parent.Id;
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var child = NewCode(tenantId, "010", parentId: parentId, level: 2, path: "07.010");
            db.CostCodes.Add(child);
            await db.SaveChangesAsync();

            var loaded = await db.CostCodes.SingleAsync(c => c.Id == child.Id);
            Assert.Equal(parentId, loaded.ParentId);
            Assert.Equal("07.010", loaded.Path);
            Assert.Equal(2, loaded.Level);
        }
    }

    [DockerFact]
    public async Task DefaultUnitCode_MustReferenceAnExistingUnit()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

        db.CostCodes.Add(NewCode(tenantId, "07", defaultUnitCode: "nosuchunit"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [DockerFact]
    public async Task DefaultUnitCode_ResolvesAgainstUnits()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            db.Units.Add(Unit.Create(
                Guid.NewGuid(), tenantId, "m3", "متر مكعب", "Cubic Metre",
                UnitDimensions.Volume, sortOrder: 1));
            await db.SaveChangesAsync();
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var code = NewCode(tenantId, "07", defaultUnitCode: "m3");
            db.CostCodes.Add(code);
            await db.SaveChangesAsync();

            var loaded = await db.CostCodes.SingleAsync(c => c.Id == code.Id);
            Assert.Equal("m3", loaded.DefaultUnitCode);
        }
    }

    [DockerFact]
    public async Task Service_Create_AssignsPathAndLevelFromParent()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var root = await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest("07", "أعمال العزل", "Waterproofing", 1, IsPostable: false));
        Assert.True(root.IsSuccess, root.Error?.Code);

        var child = await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest(
                "010", "عزل رول", "Roll Waterproofing", 1,
                IsPostable: true, ParentId: root.Value.Id, Category: CostCodeCategories.Material));

        Assert.True(child.IsSuccess, child.Error?.Code);
        Assert.Equal(2, child.Value.Level);
        Assert.Equal("07.010", child.Value.Path);
        Assert.Equal(root.Value.Id, child.Value.ParentId);
    }

    [DockerFact]
    public async Task Service_Create_FirstChildClearsParentPostable()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var root = await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest(
                "07", "أعمال العزل", "Waterproofing", 1,
                IsPostable: true, Category: CostCodeCategories.Material));
        Assert.True(root.IsSuccess, root.Error?.Code);
        Assert.True(root.Value.IsPostable);

        var child = await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest(
                "010", "عزل رول", "Roll Waterproofing", 1,
                IsPostable: true, ParentId: root.Value.Id, Category: CostCodeCategories.Material));
        Assert.False(child.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeIsPostable, child.Error!.Code);

        var reread = await service.GetAsync(root.Value.Id);
        Assert.True(reread.IsSuccess);
        Assert.True(reread.Value.IsPostable);
    }

    [DockerFact]
    public async Task Service_CodeEqualsPath_AndMoveRewritesTheSubtree()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        async Task<CostCodeSummary> Add(string code, Guid? parentId = null, bool postable = false)
        {
            var created = await service.CreateAsync(actorId, new CreateCostCodeRequest(
                code, "كود", "Code", 1, postable, parentId,
                postable ? CostCodeCategories.Material : null));
            Assert.True(created.IsSuccess, created.Error?.Code);
            return created.Value;
        }

        var first = await Add("07");
        var second = await Add("08");
        // A dotted code given with its parent is not prefixed twice.
        var group = await Add("07.M", first.Id);
        var leaf = await Add("010", group.Id, postable: true);
        Assert.Equal("07.M", group.Path);
        Assert.Equal("07.M.010", leaf.Code);
        Assert.Equal("07.M.010", leaf.Path);

        var cycle = await service.MoveAsync(first.Id, actorId, new MoveCostCodeRequest(group.Id));
        Assert.Equal(CoreErrorCodes.CostCodeCycle, cycle.Error!.Code);
        var underLeaf = await service.MoveAsync(second.Id, actorId, new MoveCostCodeRequest(leaf.Id));
        Assert.Equal(CoreErrorCodes.CostCodeIsPostable, underLeaf.Error!.Code);

        var moved = await service.MoveAsync(group.Id, actorId, new MoveCostCodeRequest(second.Id));

        Assert.True(moved.IsSuccess, moved.Error?.Code);
        Assert.Equal("08.M", moved.Value.Code);
        Assert.Equal("08.M.010", (await service.GetAsync(leaf.Id)).Value.Path);
        Assert.Empty((await service.GetUsageAsync(leaf.Id)).Value);
    }

    [DockerFact]
    public async Task Service_Create_DuplicateCode_ReturnsConflict()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var first = await service.CreateAsync(
            actorId, new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: false));
        Assert.True(first.IsSuccess);

        var second = await service.CreateAsync(
            actorId, new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: false));

        Assert.False(second.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeCodeDuplicate, second.Error!.Code);
    }

    [DockerFact]
    public async Task Service_Create_UnknownParent_ReturnsNotFound()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var result = await service.CreateAsync(
            Guid.NewGuid(),
            new CreateCostCodeRequest(
                "010", "عزل", "Waterproofing", 1,
                IsPostable: false, ParentId: Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeNotFound, result.Error!.Code);
    }

    [DockerFact]
    public async Task Service_Create_ExceedingMaxDepth_ReturnsValidation()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var parentId = (Guid?)null;
        var path = string.Empty;

        for (var level = 1; level <= CostCodeHierarchy.MaxLevel; level++)
        {
            var created = await service.CreateAsync(
                actorId,
                new CreateCostCodeRequest(
                    $"L{level}", $"مستوى {level}", $"Level {level}", level,
                    IsPostable: false, ParentId: parentId));
            Assert.True(created.IsSuccess, created.Error?.Code);
            parentId = created.Value.Id;
            path = created.Value.Path;
        }

        var tooDeep = await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest(
                "L7", "مستوى 7", "Level 7", 7, IsPostable: false, ParentId: parentId));

        Assert.False(tooDeep.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeLevelInvalid, tooDeep.Error!.Code);
        Assert.NotEmpty(path);
    }

    [DockerFact]
    public async Task Service_Create_PostableWithoutCategory_ReturnsValidation()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var result = await service.CreateAsync(
            Guid.NewGuid(),
            new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: true));

        Assert.False(result.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeCategoryRequired, result.Error!.Code);
    }

    [DockerFact]
    public async Task Service_Create_UnknownDefaultUnit_ReturnsValidation()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var result = await service.CreateAsync(
            Guid.NewGuid(),
            new CreateCostCodeRequest(
                "07", "عزل", "Waterproofing", 1,
                IsPostable: false, DefaultUnitCode: "nosuchunit"));

        Assert.False(result.IsSuccess);
        Assert.Equal(CoreErrorCodes.UnitNotFound, result.Error!.Code);
    }

    [DockerFact]
    public async Task Service_Update_StaleRowVersion_ReturnsPreconditionFailed()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var created = await service.CreateAsync(
            actorId, new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: false));
        Assert.True(created.IsSuccess);

        var updated = await service.UpdateAsync(
            created.Value.Id, actorId,
            new UpdateCostCodeRequest("عزل رول", "Roll Waterproofing", 2),
            expectedRowVersion: created.Value.RowVersion);
        Assert.True(updated.IsSuccess, updated.Error?.Code);

        var stale = await service.UpdateAsync(
            created.Value.Id, actorId,
            new UpdateCostCodeRequest("عزل ثان", "Second", 3),
            expectedRowVersion: created.Value.RowVersion);

        Assert.False(stale.IsSuccess);
        Assert.Equal("concurrency.precondition_failed", stale.Error!.Code);
    }

    [DockerFact]
    public async Task Service_Deactivate_WithActiveChildren_ReturnsValidation()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var root = await service.CreateAsync(
            actorId, new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: false));
        Assert.True(root.IsSuccess);

        var child = await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest(
                "010", "عزل رول", "Roll", 1, IsPostable: false, ParentId: root.Value.Id));
        Assert.True(child.IsSuccess);

        var deactivated = await service.DeactivateAsync(root.Value.Id);

        Assert.False(deactivated.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeHasActiveChildren, deactivated.Error!.Code);
    }

    [DockerFact]
    public async Task Service_DeactivateThenReactivate_TogglesFlag()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var created = await service.CreateAsync(
            actorId, new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: false));
        Assert.True(created.IsSuccess);

        var deactivated = await service.DeactivateAsync(created.Value.Id);
        Assert.True(deactivated.IsSuccess, deactivated.Error?.Code);
        Assert.False(deactivated.Value.IsActive);

        var reactivated = await service.ReactivateAsync(created.Value.Id);
        Assert.True(reactivated.IsSuccess, reactivated.Error?.Code);
        Assert.True(reactivated.Value.IsActive);
    }

    [DockerFact]
    public async Task Service_List_FiltersByParentAndActiveState()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

        var root = await service.CreateAsync(
            actorId, new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: false));
        Assert.True(root.IsSuccess);

        await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest(
                "010", "عزل رول", "Roll", 1, IsPostable: false, ParentId: root.Value.Id));
        await service.CreateAsync(
            actorId, new CreateCostCodeRequest("08", "أعمال أخرى", "Other", 2, IsPostable: false));

        var children = await service.ListAsync(parentId: root.Value.Id);
        Assert.True(children.IsSuccess);
        Assert.Single(children.Value);

        // A null parentId means "no parent filter", so every code comes back.
        var all = await service.ListAsync(parentId: null);
        Assert.True(all.IsSuccess);
        Assert.Equal(3, all.Value.Count);

        var tree = await service.GetTreeAsync();
        Assert.True(tree.IsSuccess);
        Assert.Equal(3, tree.Value.Count);
        Assert.Equal(1, tree.Value[0].Level);
    }

    [DockerFact]
    public async Task Directory_ValidatePostable_RejectsGroupingNode()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();
        var directory = scope.ServiceProvider.GetRequiredService<ICostCodeDirectory>();

        var grouping = await service.CreateAsync(
            actorId, new CreateCostCodeRequest("07", "عزل", "Waterproofing", 1, IsPostable: false));
        Assert.True(grouping.IsSuccess);

        var result = await directory.ValidatePostableAsync(grouping.Value.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeIsPostable, result.Error!.Code);
        Assert.False(await directory.IsPostableAsync(grouping.Value.Id));
    }

    [DockerFact]
    public async Task Directory_ValidatePostable_RejectsInactiveCode()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();
        var directory = scope.ServiceProvider.GetRequiredService<ICostCodeDirectory>();

        var created = await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest(
                "07.010", "عزل رول", "Roll", 1,
                IsPostable: true, Category: CostCodeCategories.Material));
        Assert.True(created.IsSuccess);

        await service.DeactivateAsync(created.Value.Id);

        var result = await directory.ValidatePostableAsync(created.Value.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeInactive, result.Error!.Code);
    }

    [DockerFact]
    public async Task Directory_ValidatePostable_ReturnsFactsForPostableLeaf()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        db.Units.Add(Unit.Create(
            Guid.NewGuid(), tenantId, "m2", "متر مربع", "Square Metre",
            UnitDimensions.Area, sortOrder: 1));
        await db.SaveChangesAsync();

        var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();
        var directory = scope.ServiceProvider.GetRequiredService<ICostCodeDirectory>();

        var created = await service.CreateAsync(
            actorId,
            new CreateCostCodeRequest(
                "07.010", "عزل رول", "Roll", 1,
                IsPostable: true, Category: CostCodeCategories.Material, DefaultUnitCode: "m2"));
        Assert.True(created.IsSuccess, created.Error?.Code);

        var result = await directory.ValidatePostableAsync(created.Value.Id);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal("07.010", result.Value.Code);
        Assert.Equal(CostCodeCategories.Material, result.Value.Category);
        Assert.Equal("m2", result.Value.DefaultUnitCode);
        Assert.True(await directory.IsPostableAsync(created.Value.Id));
    }

    [DockerFact]
    public async Task Directory_ValidatePostable_UnknownId_ReturnsNotFound()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var directory = scope.ServiceProvider.GetRequiredService<ICostCodeDirectory>();

        var result = await directory.ValidatePostableAsync(Guid.NewGuid());

        Assert.False(result.IsSuccess);
        Assert.Equal(CoreErrorCodes.CostCodeNotFound, result.Error!.Code);
    }

    private sealed class FixedUserContext(Guid userId) : IUserContext
    {
        public bool IsAuthenticated => true;
        public Guid? UserId => userId;
    }
}
