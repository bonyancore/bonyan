using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Files;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Files;

/// <summary>
/// PLT-218a on real PostgreSQL under least-privilege role <c>app</c> (RLS enabled).
/// Verifies project-linked file access: active member allowed, non-member denied,
/// ended membership denied, and cross-tenant member denied.
/// </summary>
public sealed class PostgresFileAccessCheckerPostgresTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    [PostgresFact]
    public async Task ProjectLinkedFile_EnforcesProjectMembershipAndTenantIsolation()
    {
        if (!fixture.Enabled) return;

        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var memberA = Guid.CreateVersion7();
        var nonMemberA = Guid.CreateVersion7();
        var endedMemberA = Guid.CreateVersion7();
        var memberB = Guid.CreateVersion7();
        var projectA = Guid.CreateVersion7();
        var projectB = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;

        await SeedAsync(tenantA, tenantB, memberA, nonMemberA, endedMemberA, memberB, projectA, projectB, now);

        using var provider = BuildAppRoleProvider();
        var checker = provider.GetRequiredService<IFileAccessChecker>();
        Assert.IsType<PostgresFileAccessChecker>(checker);

        Assert.True(await checker.CanReadLinkedRecordAsync(tenantA, "project", projectA, memberA));
        Assert.False(await checker.CanReadLinkedRecordAsync(tenantA, "project", projectA, nonMemberA));
        Assert.False(await checker.CanReadLinkedRecordAsync(tenantA, "project", projectA, endedMemberA));
        Assert.False(await checker.CanReadLinkedRecordAsync(tenantA, "project", projectA, memberB));
        Assert.False(await checker.CanReadLinkedRecordAsync(tenantB, "project", projectA, memberB));
        Assert.True(await checker.CanReadLinkedRecordAsync(tenantB, "project", projectB, memberB));
        Assert.False(await checker.CanReadLinkedRecordAsync(tenantB, "project", projectA, memberA));
        Assert.False(await checker.CanReadLinkedRecordAsync(tenantA, "unknown.entity", projectA, memberA));
    }

    private async Task SeedAsync(
        Guid tenantA,
        Guid tenantB,
        Guid memberA,
        Guid nonMemberA,
        Guid endedMemberA,
        Guid memberB,
        Guid projectA,
        Guid projectB,
        DateTimeOffset now)
    {
        await using (var bootstrapConn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await bootstrapConn.OpenAsync();
            await using var cmd = bootstrapConn.CreateCommand();
            cmd.CommandText = "CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;";
            await cmd.ExecuteNonQueryAsync();
            await bootstrapConn.ReloadTypesAsync();
        }

        await using var dataSource = new NpgsqlDataSourceBuilder(fixture.AdminConnectionString).Build();
        var adminOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                dataSource,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        var tenantContext = new SettableTenantContext();
        await using var db = new PlatformDbContext(adminOptions, tenantContext);

        db.Tenants.AddRange(
            Tenant.Create(tenantA, $"fa-{tenantA:N}"[..20], null, "Tenant A", "starter"),
            Tenant.Create(tenantB, $"fb-{tenantB:N}"[..20], null, "Tenant B", "starter"));
        await db.SaveChangesAsync();

        var ta = TenantId.From(tenantA);
        var tb = TenantId.From(tenantB);
        db.Users.AddRange(
            User.Create(memberA, ta, $"m1-{memberA:N}@example.test", null, "Member A"),
            User.Create(nonMemberA, ta, $"nm-{nonMemberA:N}@example.test", null, "NonMember A"),
            User.Create(endedMemberA, ta, $"em-{endedMemberA:N}@example.test", null, "EndedMember A"),
            User.Create(memberB, tb, $"mb-{memberB:N}@example.test", null, "Member B"));
        await db.SaveChangesAsync();

        db.ProjectMembers.AddRange(
            ProjectMember.Create(Guid.CreateVersion7(), ta, projectA, memberA, null, null, null, memberA, now, endedOn: null),
            ProjectMember.Create(Guid.CreateVersion7(), ta, projectA, endedMemberA, null, null, null, memberA, now,
                endedOn: DateOnly.FromDateTime(now.UtcDateTime).AddDays(-1)),
            ProjectMember.Create(Guid.CreateVersion7(), tb, projectB, memberB, null, null, null, memberB, now, endedOn: null));
        await db.SaveChangesAsync();
    }

    private ServiceProvider BuildAppRoleProvider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString,
                ["Identity:JwtSigningKey"] = "0123456789abcdef0123456789abcdef",
                ["Identity:MfaEncryptionKey"] = "0123456789abcdef0123456789abcdef",
                ["Files:UploadThing:ApiKey"] = "sk_live_test",
                ["Files:UploadThing:AppId"] = "app123",
                ["Files:Scanner:Provider"] = "ClamAV",
                ["Files:ClamAV:Host"] = "127.0.0.1",
                ["Files:ClamAV:Port"] = "3310"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new TestEnvironment(Environments.Production));
        services.AddSingleton<IConfiguration>(config);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddPlatformInfrastructure(config);

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    private sealed class TestEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
