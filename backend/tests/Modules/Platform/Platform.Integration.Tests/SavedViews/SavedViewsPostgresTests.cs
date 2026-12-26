using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.SavedViews;
using Construction.Platform.Core.Domain.SavedViews;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Platform.Infrastructure.SavedViews;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using System.Text.Json;
using Xunit;

namespace Construction.Platform.Integration.Tests.SavedViews;

[Collection("PlatformPostgres")]
public sealed class SavedViewsPostgresTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly Guid TenantA = Guid.Parse("5a111111-1111-7111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("5a222222-2222-7222-8222-222222222222");
    private static readonly Guid UserA = Guid.Parse("5a333333-3333-7333-8333-333333333333");
    private static readonly Guid UserB = Guid.Parse("5a444444-4444-7444-8444-444444444444");

    private async Task EnsureUserAsync(Guid tenantId, Guid userId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.users (id, tenant_id, email, full_name_ar, full_name_en, status, password_hash, locale, numerals, created_at, updated_at)
            VALUES (@id, @tid, @email, 'مستخدم', 'User', 'active', 'hash', 'en', 'latin', now(), now())
            ON CONFLICT (id) DO NOTHING;
            """;
        cmd.Parameters.AddWithValue("id", userId);
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("email", $"u-{userId:N}@example.com");
        await cmd.ExecuteNonQueryAsync();
    }

    private static PostgresSavedViewService Service(string connectionString, Guid tenantId)
    {
        var setter = new SettableTenantContext();
        setter.SetTenant(TenantId.From(tenantId));
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(connectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        var db = new PlatformDbContext(options, setter);
        return new PostgresSavedViewService(db, setter, TimeProvider.System);
    }

    [PostgresFact]
    public async Task Create_and_Get_round_trip()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, UserA);
        var svc = Service(fixture.AdminConnectionString, TenantA);
        var state = JsonDocument.Parse("{\"filter\":\"open\"}").RootElement;
        var created = await svc.CreateAsync(TenantA, UserA, new CreateSavedViewRequest("platform", "tasks.board", "Board", state));
        Assert.True(created.IsSuccess, created.Error?.Message);
        var fetched = await svc.GetAsync(TenantA, UserA, created.Value.Id);
        Assert.True(fetched.IsSuccess);
        Assert.Equal("Board", fetched.Value.Name);
        Assert.Equal("tasks.board", fetched.Value.ViewKey);
    }

    [PostgresFact]
    public async Task List_returns_personal_and_shared()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, UserA);
        await EnsureUserAsync(TenantA, UserB);
        var state = JsonDocument.Parse("{\"x\":1}").RootElement;
        var svcA = Service(fixture.AdminConnectionString, TenantA);
        await svcA.CreateAsync(TenantA, UserA, new CreateSavedViewRequest("platform", "tasks.board", "Shared one", state, IsShared: true));
        var svcB = Service(fixture.AdminConnectionString, TenantA);
        var list = await svcB.ListAsync(TenantA, UserB);
        Assert.True(list.IsSuccess);
        Assert.Contains(list.Value.Items, v => v.Name == "Shared one");
    }

    [PostgresFact]
    public async Task Update_requires_owner()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, UserA);
        await EnsureUserAsync(TenantA, UserB);
        var state = JsonDocument.Parse("{\"x\":1}").RootElement;
        var svc = Service(fixture.AdminConnectionString, TenantA);
        var created = await svc.CreateAsync(TenantA, UserA, new CreateSavedViewRequest("platform", "tasks.board", "Mine", state));
        Assert.True(created.IsSuccess);
        var svcB = Service(fixture.AdminConnectionString, TenantA);
        var upd = await svcB.UpdateAsync(TenantA, UserB, created.Value.Id, new UpdateSavedViewRequest(Name: "Hijack"));
        Assert.False(upd.IsSuccess);
    }

    [PostgresFact]
    public async Task SetDefault_toggles_and_clears_previous()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, UserA);
        var state = JsonDocument.Parse("{\"x\":1}").RootElement;
        var svc = Service(fixture.AdminConnectionString, TenantA);
        var v1 = await svc.CreateAsync(TenantA, UserA, new CreateSavedViewRequest("platform", "tasks.board", "V1", state, IsDefault: true));
        var v2 = await svc.CreateAsync(TenantA, UserA, new CreateSavedViewRequest("platform", "tasks.board", "V2", state));
        Assert.True(v1.IsSuccess && v2.IsSuccess);
        var set = await svc.SetDefaultAsync(TenantA, UserA, v2.Value.Id, true);
        Assert.True(set.IsSuccess);
        Assert.True(set.Value.IsDefault);
        var v1Reload = await svc.GetAsync(TenantA, UserA, v1.Value.Id);
        Assert.False(v1Reload.Value.IsDefault);
    }

    [PostgresFact]
    public async Task Delete_removes_view()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, UserA);
        var state = JsonDocument.Parse("{\"x\":1}").RootElement;
        var svc = Service(fixture.AdminConnectionString, TenantA);
        var created = await svc.CreateAsync(TenantA, UserA, new CreateSavedViewRequest("platform", "tasks.board", "Del", state));
        Assert.True(created.IsSuccess);
        var del = await svc.DeleteAsync(TenantA, UserA, created.Value.Id);
        Assert.True(del.IsSuccess);
        var get = await svc.GetAsync(TenantA, UserA, created.Value.Id);
        Assert.False(get.IsSuccess);
    }

    [PostgresFact]
    public async Task Rls_hides_other_tenant_views()
    {
        if (!fixture.Enabled) return;
        await EnsureUserAsync(TenantA, UserA);
        await EnsureUserAsync(TenantB, UserB);
        var state = JsonDocument.Parse("{\"x\":1}").RootElement;
        var svcA = Service(fixture.AdminConnectionString, TenantA);
        var created = await svcA.CreateAsync(TenantA, UserA, new CreateSavedViewRequest("platform", "tasks.board", "A-only", state));
        Assert.True(created.IsSuccess);

        // App-role connection scoped to TenantB should not see TenantA's view
        await using var conn = new NpgsqlConnection(fixture.AppConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var setTenant = conn.CreateCommand())
        {
            setTenant.Transaction = tx;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
            setTenant.Parameters.AddWithValue("tid", TenantB.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT count(*) FROM platform.saved_views WHERE id = @id;";
        cmd.Parameters.AddWithValue("id", created.Value.Id);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        await tx.RollbackAsync();
        Assert.Equal(0, count);
    }
}
