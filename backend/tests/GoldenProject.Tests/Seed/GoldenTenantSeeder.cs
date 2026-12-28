using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Contracts;
using Construction.Cost.Infrastructure.Persistence;
using Construction.GoldenProject.Tests.Support;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.GoldenProject.Tests.Seed;

/// <summary>
/// Builds the golden tenant through the product's own services and endpoints, never by writing another
/// module's tables, so business rules and events run. Running it again only reads what exists.
/// </summary>
public sealed class GoldenTenantSeeder(WebApplicationFactory<Program> factory)
{
    private static readonly string[] GoldenProjectMemberRoles = ["cost_qs_engineer", "owner_executive"];
    private static readonly string[] Modules = ["cost", "planning", "procurement", "reporting_basic"];

    public async Task<GoldenTenant> SeedAsync(CancellationToken ct = default)
    {
        var existing = await FindTenantAsync(ct);
        if (existing is not null)
        {
            return await LoadAsync(existing.Value, ct);
        }

        var (tenantId, users) = await ProvisionTenantAsync(GoldenData.TenantCode, GoldenData.Roles, ct);
        var admin = users["tenant_admin"];
        var approver = users["owner_executive"];

        await InTenantAsync(tenantId, async sp =>
            Ok(await sp.GetRequiredService<ISeedService>().RunAsync(admin, ct: ct)));

        var client = await CreatePartyAsync(tenantId, admin, approver, "Golden Client", "client", ct);
        var supplier = await CreatePartyAsync(tenantId, admin, approver, "Golden Supplies", "supplier", ct);
        var subcontractor = await CreatePartyAsync(
            tenantId, admin, approver, "Golden Plumbing Works", "subcontractor", ct);

        var (projectId, plumbingId, concreteId, costCodeId) = await CreateProjectAsync(tenantId, admin, client, ct);

        // Make the cost engineer and owner executive project members so project-scoped
        // cost endpoints (budget create, etc.) pass the membership check.
        await InTenantAsync(tenantId, async sp =>
        {
            var db = sp.GetRequiredService<PlatformDbContext>();
            var now = sp.GetRequiredService<Construction.Kernel.IClock>().UtcNow;
            foreach (var roleCode in GoldenProjectMemberRoles)
            {
                if (!users.TryGetValue(roleCode, out var userId)) continue;
                db.ProjectMembers.Add(ProjectMember.Create(
                    Ids.New(),
                    TenantId.From(tenantId),
                    projectId,
                    userId,
                    null,
                    null,
                    canSeeCosts: true,
                    addedBy: admin,
                    nowUtc: now));
            }
            await db.SaveChangesAsync(ct);
        });

        var (cementId, pipeId) = await CreateMaterialsAsync(tenantId, admin, ct);
        var budgetId = await ApproveBudgetAsync(tenantId, users, projectId, plumbingId, costCodeId, ct);

        return new GoldenTenant(
            tenantId, users, projectId, plumbingId, concreteId,
            client, supplier, subcontractor, cementId, pipeId, budgetId);
    }

    /// <summary>An active tenant with the module entitlements and one user per requested system role.</summary>
    public async Task<(Guid TenantId, Dictionary<string, Guid> Users)> ProvisionTenantAsync(
        string code, IReadOnlyList<string> roles, CancellationToken ct = default)
    {
        var tenantId = Guid.NewGuid();
        var tenant = TenantId.From(tenantId);
        var users = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var now = TimeProvider.System.GetUtcNow();

        await InTenantAsync(tenantId, async sp =>
        {
            var db = sp.GetRequiredService<PlatformDbContext>();
            db.Tenants.Add(Tenant.Create(tenantId, code, "شركة " + code, code + " Construction", "growth"));
            await db.SaveChangesAsync(ct);

            await sp.GetRequiredService<ITenantRoleProvisioner>().ProvisionTenantAsync(tenantId, ct);

            foreach (var roleCode in roles)
            {
                var userId = Guid.NewGuid();
                var email = code == GoldenData.TenantCode
                    ? GoldenData.Email(roleCode)
                    : $"{roleCode}@{code}.test";
                var user = User.Create(userId, tenant, email, roleCode, roleCode);
                user.SetPassword("hashed_pw", now);
                db.Users.Add(user);
                await db.SaveChangesAsync(ct);

                var role = await db.Roles.FirstAsync(r => r.TenantId == tenant && r.Code == roleCode, ct);
                db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenant, userId, role.Id, null, null, now, null));
                await db.SaveChangesAsync(ct);
                users[roleCode] = userId;
            }
        });

        foreach (var module in Modules)
        {
            await InTenantAsync(tenantId, async sp =>
                Ok(await sp.GetRequiredService<IEntitlementManagementService>().GrantOrUpdateAsync(
                    new GrantOrUpdateEntitlementCommand(
                        tenantId, module, EntitlementSource.Plan, "growth", EntitlementStatus.Active,
                        DateOnly.FromDateTime(now.UtcDateTime), null),
                    ct)));
        }

        await InTenantAsync(tenantId, async sp =>
        {
            var db = sp.GetRequiredService<PlatformDbContext>();
            (await db.Tenants.SingleAsync(t => t.Id == tenantId, ct)).Activate();
            await db.SaveChangesAsync(ct);
        });

        return (tenantId, users);
    }

    /// <summary>An HTTP client carrying a real access token; permissions come from the database.</summary>
    public HttpClient ClientFor(Guid tenantId, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
            UserId.From(userId), TenantId.From(tenantId), $"{userId:N}@golden.test",
            roles: Array.Empty<string>(), permissions: Array.Empty<string>());

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private Task<Guid> CreatePartyAsync(
        Guid tenantId, Guid actor, Guid approver, string name, string role, CancellationToken ct) =>
        InTenantAsync(tenantId, async sp =>
        {
            var parties = sp.GetRequiredService<IPartyService>();
            var party = Ok(await parties.CreateAsync(
                actor, new CreatePartyRequest("company", "EG", NameEn: name, Roles: [role]), ct));

            if (party.Status == "pending_review")
            {
                Ok(await parties.ApproveAsync(party.Id, approver, ct));
            }

            return party.Id;
        });

    private async Task<(Guid ProjectId, Guid PlumbingId, Guid ConcreteId, Guid CostCodeId)> CreateProjectAsync(
        Guid tenantId, Guid actor, Guid clientPartyId, CancellationToken ct)
    {
        var projectId = await InTenantAsync(tenantId, async sp =>
        {
            var projects = sp.GetRequiredService<IProjectService>();
            var project = Ok(await projects.CreateAsync(
                actor,
                new CreateProjectRequest(
                    "المشروع الذهبي", "commercial", GoldenData.Currency,
                    NameEn: GoldenData.ProjectNameEn,
                    ClientPartyId: clientPartyId,
                    PlannedStartDate: new DateOnly(2026, 1, 1),
                    PlannedEndDate: new DateOnly(2026, 12, 31)),
                ct));
            if (project.Status == "draft")
            {
                Ok(await projects.StartSetupAsync(project.Id, actor, ct: ct));
            }

            return project.Id;
        });

        await InTenantAsync(tenantId, async sp =>
        {
            var zones = sp.GetRequiredService<IZoneService>();
            var building = Ok(await zones.CreateAsync(
                actor,
                new CreateZoneRequest(projectId, "B1", "المبنى الأول", "building", 1, NameEn: "Building 1"),
                ct));
            Ok(await zones.GenerateFloorsAsync(
                actor, projectId, new GenerateFloorsRequest(building.Id, Basements: 0, Floors: 2), ct));
        });

        var plumbingId = await CreateWorkPackageAsync(
            tenantId, actor, projectId, GoldenData.PlumbingTradeCode, "أعمال السباكة", "Plumbing", ct);
        var concreteId = await CreateWorkPackageAsync(
            tenantId, actor, projectId, "03", "الهيكل الخرساني", "Concrete structure", ct);

        var costCodeId = await InTenantAsync(tenantId, async sp =>
            (await sp.GetRequiredService<CoreDbContext>().CostCodes.AsNoTracking()
                .SingleAsync(c => c.Code == GoldenData.PlumbingSubcontractCostCode, ct)).Id);

        await InTenantAsync(tenantId, async sp =>
            Ok(await sp.GetRequiredService<IWorkPackageService>().SetCostCodesAsync(
                plumbingId, actor, new SetWorkPackageCostCodesRequest([costCodeId], costCodeId), ct)));

        await InTenantAsync(tenantId, async sp =>
            Ok(await sp.GetRequiredService<IProjectService>().ActivateAsync(
                projectId, actor,
                new ActivateProjectRequest(new DateOnly(2026, 1, 1), "golden seed", Override: true),
                mayOverrideBlockers: true,
                ct: ct)));

        return (projectId, plumbingId, concreteId, costCodeId);
    }

    private Task<Guid> CreateWorkPackageAsync(
        Guid tenantId, Guid actor, Guid projectId, string tradeCode, string nameAr, string nameEn,
        CancellationToken ct) =>
        InTenantAsync(tenantId, async sp =>
        {
            var trades = Ok(await sp.GetRequiredService<ITradeService>().ListTradesAsync(ct: ct));
            var trade = trades.Single(t => t.Code == tradeCode);
            var workPackage = Ok(await sp.GetRequiredService<IWorkPackageService>().CreateAsync(
                actor,
                new CreateWorkPackageRequest(
                    projectId, trade.Id, nameAr, nameEn, trade.DefaultProgressMethod, trade.IsTimeRelated),
                ct));

            return workPackage.Id;
        });

    private Task<(Guid CementId, Guid PipeId)> CreateMaterialsAsync(
        Guid tenantId, Guid actor, CancellationToken ct) =>
        InTenantAsync(tenantId, async sp =>
        {
            var materials = sp.GetRequiredService<IMaterialService>();
            var category = Ok(await materials.CreateCategoryAsync(
                actor,
                new CreateMaterialCategoryRequest("GLD", "مواد المشروع الذهبي", "Golden materials", 30, "low", 1),
                ct));

            var cement = Ok(await materials.CreateAsync(
                actor,
                new CreateMaterialRequest(category.Id, "أسمنت بورتلاندي", GoldenData.CementNameEn, "t"),
                creatorCanApprove: true,
                ct));
            var pipe = Ok(await materials.CreateAsync(
                actor,
                new CreateMaterialRequest(category.Id, "مواسير PPR", GoldenData.PipeNameEn, "m"),
                creatorCanApprove: true,
                ct));

            Ok(await sp.GetRequiredService<IUnitService>().AddConversionAsync(
                actor,
                new CreateUnitConversionRequest(
                    "bag", "t", GoldenData.CementTonnesPerBag, "pack", MaterialId: cement.Id),
                ct));

            return (cement.Id, pipe.Id);
        });

    /// <summary>Policy, draft, lines, submit and approve over HTTP, each by the role that does it.</summary>
    private async Task<Guid> ApproveBudgetAsync(
        Guid tenantId, Dictionary<string, Guid> users, Guid projectId, Guid workPackageId, Guid costCodeId,
        CancellationToken ct)
    {
        using var admin = ClientFor(tenantId, users["tenant_admin"]);
        using var engineer = ClientFor(tenantId, users["cost_qs_engineer"]);
        using var owner = ClientFor(tenantId, users["owner_executive"]);

        await SendAsync<object>(admin, HttpMethod.Post, "/api/v1/platform/approvals/policies",
            new CreateApprovalPolicyRequest(
                Code: "golden-budget",
                RecordType: ICostBudgetPlatformGateway.RecordType,
                MinAmount: 0m,
                MaxAmount: null,
                Currency: GoldenData.Currency,
                ProjectId: null,
                Trade: null,
                Priority: 10,
                EffectiveFrom: new DateOnly(2020, 1, 1),
                EffectiveTo: null,
                Steps: [new CreateApprovalStepRequest("user", [users["owner_executive"]], null)]),
            ct);

        var draft = await SendAsync<BudgetDto>(
            engineer, HttpMethod.Post, "/api/v1/cost/budgets", new CreateBudgetRequest(projectId), ct);

        await SendAsync<BudgetDto>(
            engineer, HttpMethod.Put, $"/api/v1/cost/budgets/{draft.Id}/lines",
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(workPackageId, costCodeId, 0m, 0m, GoldenData.PlumbingBac, 0m, 0m)]),
            ct,
            ifMatch: draft.RowVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var submitted = await SendAsync<BudgetDto>(
            engineer, HttpMethod.Post, $"/api/v1/cost/budgets/{draft.Id}/submit", null, ct);

        var instanceUrl = $"/api/v1/platform/approvals/instances/{submitted.ApprovalInstanceId}";
        var instance = await SendAsync<ApprovalInstanceDto>(owner, HttpMethod.Get, instanceUrl, null, ct);

        await SendAsync<object>(
            owner, HttpMethod.Post, instanceUrl + "/approve", new ApprovalDecisionRequest("golden seed"), ct,
            ifMatch: instance.RowVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));

        await OutboxDrain.RunAsync(factory.Services, ct);

        var approved = await SendAsync<BudgetDto>(
            engineer, HttpMethod.Get, $"/api/v1/cost/budgets/{draft.Id}", null, ct);

        return approved.Status == "approved"
            ? approved.Id
            : throw new InvalidOperationException($"Golden budget is '{approved.Status}', not approved.");
    }

    private static async Task<T> SendAsync<T>(
        HttpClient client, HttpMethod method, string url, object? body, CancellationToken ct, string? ifMatch = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        if (method == HttpMethod.Post)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        }

        using var response = await client.SendAsync(request, ct);
        if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.NoContent))
        {
            throw new InvalidOperationException(
                $"{method} {url} -> {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(ct)}");
        }

        // Commands such as an approval decision answer with an empty body; their callers ask for object.
        return typeof(T) == typeof(object)
            ? default!
            : (await response.Content.ReadFromJsonAsync<T>(ct))!;
    }

    private async Task<Guid?> FindTenantAsync(CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Code == GoldenData.TenantCode, ct);

        return tenant?.Id;
    }

    private Task<GoldenTenant> LoadAsync(Guid tenantId, CancellationToken ct) =>
        InTenantAsync(tenantId, async sp =>
        {
            var platform = sp.GetRequiredService<PlatformDbContext>();
            var core = sp.GetRequiredService<CoreDbContext>();
            var cost = sp.GetRequiredService<CostDbContext>();
            var tenant = TenantId.From(tenantId);

            var users = new Dictionary<string, Guid>(StringComparer.Ordinal);
            foreach (var role in GoldenData.Roles)
            {
                var email = GoldenData.Email(role);
                users[role] = (await platform.Users.AsNoTracking()
                    .SingleAsync(u => u.TenantId == tenant && u.Email == email, ct)).Id;
            }

            var project = await core.Projects.AsNoTracking()
                .SingleAsync(p => p.NameEn == GoldenData.ProjectNameEn, ct);
            var workPackages = await core.WorkPackages.AsNoTracking()
                .Where(w => w.ProjectId == project.Id)
                .ToListAsync(ct);
            var parties = await core.Parties.AsNoTracking().ToListAsync(ct);
            var materials = await core.Materials.AsNoTracking().ToListAsync(ct);
            var budget = await cost.Budgets.AsNoTracking().SingleAsync(b => b.ProjectId == project.Id, ct);

            return new GoldenTenant(
                tenantId,
                users,
                project.Id,
                workPackages.Single(w => w.Code == GoldenData.PlumbingTradeCode).Id,
                workPackages.Single(w => w.Code == "03").Id,
                parties.Single(p => p.NameEn == "Golden Client").Id,
                parties.Single(p => p.NameEn == "Golden Supplies").Id,
                parties.Single(p => p.NameEn == "Golden Plumbing Works").Id,
                materials.Single(m => m.NameEn == GoldenData.CementNameEn).Id,
                materials.Single(m => m.NameEn == GoldenData.PipeNameEn).Id,
                budget.Id);
        });

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(tenantId));

        return await action(scope.ServiceProvider);
    }

    private async Task InTenantAsync(Guid tenantId, Func<IServiceProvider, Task> action) =>
        await InTenantAsync(tenantId, async sp =>
        {
            await action(sp);
            return true;
        });

    private static T Ok<T>(Result<T> result) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"{result.Error.Code}: {result.Error.Message}");
}
