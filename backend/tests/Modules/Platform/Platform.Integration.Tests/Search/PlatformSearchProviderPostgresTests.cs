using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Search;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Search;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Search;

[Collection("PlatformPostgres")]
public sealed class PlatformSearchProviderPostgresTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly Guid TenantA = Guid.Parse("6a111111-1111-7111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("6a222222-2222-7222-8222-222222222222");
    private static readonly Guid ActorA = Guid.Parse("6a333333-3333-7333-8333-333333333333");
    private static readonly Guid ActorB = Guid.Parse("6a555555-5555-7555-8555-555555555555");
    private static readonly Guid OtherActor = Guid.Parse("6a444444-4444-7444-8444-444444444444");

    private sealed class TestAuthorizationContext(bool viewAllTasks, bool viewUsers) : IAuthorizationContext
    {
        public Task<bool> HasPermissionAsync(Guid tenantId, Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(permissionCode switch
            {
                "platform.task.view_all" => viewAllTasks,
                "platform.user.view" => viewUsers,
                _ => false
            });

        public Task<EffectivePermissionScope> GetPermissionScopeAsync(Guid tenantId, Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(EffectivePermissionScope.None);

        public Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EffectiveAuthorizationSnapshot([], new Dictionary<string, FieldScope>()));

        public void InvalidateTenantCache(Guid tenantId) { }
    }

    private sealed class TestVisibilityService(Guid? visibleProjectId) : IProjectVisibilityService
    {
        public Task<ProjectVisibilityScope> GetVisibilityAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProjectVisibilityScope(
                ViewAll: visibleProjectId is null,
                VisibleProjectIds: visibleProjectId is null ? new HashSet<Guid>() : new HashSet<Guid> { visibleProjectId.Value }));

        public Task<bool> CanAccessProjectAsync(Guid tenantId, Guid userId, Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromResult(visibleProjectId is null || visibleProjectId == projectId);
    }

    private async Task EnsureUserAsync(Guid tenantId, Guid userId, string name)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.users (id, tenant_id, email, full_name_ar, full_name_en, status, password_hash, locale, numerals, created_at, updated_at)
            VALUES (@id, @tid, @email, @nameAr, @nameEn, 'active', 'hash', 'en', 'latin', now(), now())
            ON CONFLICT (id) DO UPDATE SET full_name_ar = EXCLUDED.full_name_ar, full_name_en = EXCLUDED.full_name_en, status = 'active', password_hash = 'hash', updated_at = now();
            """;
        cmd.Parameters.AddWithValue("id", userId);
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("email", $"search-{userId:N}@example.com");
        cmd.Parameters.AddWithValue("nameAr", name);
        cmd.Parameters.AddWithValue("nameEn", name);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task InsertTaskAsync(Guid tenantId, Guid assigneeId, string number, string title)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.tasks
                (id, tenant_id, number, title_text, status, priority, assignee_id, row_version, created_at)
            VALUES
                (@id, @tid, @number, @title, 'open', 'normal', @assignee, 1, now());
            """;
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("number", number);
        cmd.Parameters.AddWithValue("title", title);
        cmd.Parameters.AddWithValue("assignee", assigneeId);
        await cmd.ExecuteNonQueryAsync();
    }

    private static PlatformSearchProvider Provider(string connectionString, bool viewAllTasks, bool viewUsers, Guid? visibleProject = null) =>
        new(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString
            }).Build(),
            new TestAuthorizationContext(viewAllTasks, viewUsers),
            new TestVisibilityService(visibleProject));

    [PostgresFact]
    public async Task Search_finds_tasks_and_isolates_tenants()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, ActorA, "Search Actor");
        await EnsureUserAsync(TenantB, ActorB, "Search Actor");
        await InsertTaskAsync(TenantA, ActorA, "TSK-S-001", "Needle alpha task");
        await InsertTaskAsync(TenantB, ActorB, "TSK-S-002", "Needle alpha task other");

        var provider = Provider(fixture.AppConnectionString, viewAllTasks: true, viewUsers: false);
        var hits = await provider.SearchAsync(TenantA, ActorA, new SearchQuery("Needle"));
        Assert.Single(hits);
        Assert.Equal("platform.task", hits[0].EntityType);

        var otherHits = await provider.SearchAsync(TenantB, ActorB, new SearchQuery("Needle"));
        Assert.Single(otherHits);
        Assert.NotEqual(hits[0].EntityId, otherHits[0].EntityId);
    }

    [PostgresFact]
    public async Task Search_limits_to_assigned_tasks_when_view_all_absent()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, ActorA, "Search Actor");
        await EnsureUserAsync(TenantA, OtherActor, "Other Actor");
        await InsertTaskAsync(TenantA, ActorA, "TSK-S-010", "Visible beta task");
        await InsertTaskAsync(TenantA, OtherActor, "TSK-S-011", "Hidden beta task");

        var provider = Provider(fixture.AppConnectionString, viewAllTasks: false, viewUsers: false);
        var hits = await provider.SearchAsync(TenantA, ActorA, new SearchQuery("beta"));
        Assert.Single(hits);
        Assert.Contains("Visible", hits[0].Title, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Search_respects_per_provider_limit()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, ActorA, "Search Actor");
        for (var i = 0; i < 7; i++)
        {
            await InsertTaskAsync(TenantA, ActorA, $"TSK-S-1{i:00}", $"Gamma item {i}");
        }

        var provider = Provider(fixture.AppConnectionString, viewAllTasks: true, viewUsers: false);
        var hits = await provider.SearchAsync(TenantA, ActorA, new SearchQuery("Gamma", PerProviderLimit: 3));
        Assert.Equal(3, hits.Count);
    }

    [PostgresFact]
    public async Task Search_users_requires_permission()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, ActorA, "Delta Person");
        await EnsureUserAsync(TenantA, OtherActor, "Delta Other");

        var withoutPermission = Provider(fixture.AppConnectionString, viewAllTasks: true, viewUsers: false);
        var none = await withoutPermission.SearchAsync(TenantA, ActorA, new SearchQuery("Delta"));
        Assert.DoesNotContain(none, h => h.EntityType == "platform.user");

        var withPermission = Provider(fixture.AppConnectionString, viewAllTasks: true, viewUsers: true);
        var some = await withPermission.SearchAsync(TenantA, ActorA, new SearchQuery("Delta"));
        Assert.Contains(some, h => h.EntityType == "platform.user");
    }
}
