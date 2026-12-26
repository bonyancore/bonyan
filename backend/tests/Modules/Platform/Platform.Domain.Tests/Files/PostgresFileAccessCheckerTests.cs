using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Files;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Infrastructure.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Platform.Domain.Tests.Files;

/// <summary>
/// PLT-218a: verifies record-based dispatch, scope-per-call lifetime safety, tenant scoping, and
/// fail-closed behavior in <see cref="PostgresFileAccessChecker"/>.
/// </summary>
public sealed class PostgresFileAccessCheckerTests
{
    private static readonly Guid TenantId = Guid.Parse("7f111111-1111-7111-8111-111111111111");
    private static readonly Guid UserId = Guid.Parse("7f333333-3333-7333-8333-333333333333");
    private static readonly Guid EntityId = Guid.Parse("7f444444-4444-7444-8444-444444444444");

    [Fact]
    public async Task UnknownEntityType_ReturnsFalse()
    {
        using var provider = BuildProvider(services =>
            services.AddScoped<IProjectVisibilityService>(_ => new StubProjectVisibility(allow: true)));

        var checker = provider.GetRequiredService<PostgresFileAccessChecker>();

        var allowed = await checker.CanReadLinkedRecordAsync(TenantId, "unknown.widget", EntityId, UserId);

        Assert.False(allowed);
    }

    [Theory]
    [InlineData("project", true)]
    [InlineData("project", false)]
    [InlineData("core.project", true)]
    [InlineData("CORE.PROJECT", false)]
    public async Task ProjectEntityType_DelegatesToProjectVisibilityServiceWithTenantScope(
        string entityType,
        bool expected)
    {
        Guid? observedTenant = null;
        using var provider = BuildProvider(services =>
        {
            services.AddScoped<ITenantSetter, TestTenantSetter>();
            services.AddScoped<IProjectVisibilityService>(sp =>
                new StubProjectVisibility(expected, onCheck: () =>
                {
                    observedTenant = sp.GetService<ITenantSetter>() is TestTenantSetter setter
                        ? setter.CurrentTenant
                        : null;
                }));
        });

        var checker = provider.GetRequiredService<PostgresFileAccessChecker>();

        var allowed = await checker.CanReadLinkedRecordAsync(TenantId, entityType, EntityId, UserId);

        Assert.Equal(expected, allowed);
        Assert.Equal(TenantId, observedTenant);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CustomPolicy_IsInvokedForMatchingEntityType(bool policyResult)
    {
        var invoked = false;
        using var provider = BuildProvider(services =>
        {
            services.AddScoped<IProjectVisibilityService>(_ => new StubProjectVisibility(allow: false));
            services.AddScoped<IFileLinkedRecordAccessPolicy>(_ =>
                new StubPolicy("procurement.purchase_request", (_, _, _, _) =>
                {
                    invoked = true;
                    return Task.FromResult(policyResult);
                }));
        });

        var checker = provider.GetRequiredService<PostgresFileAccessChecker>();

        var allowed = await checker.CanReadLinkedRecordAsync(
            TenantId, "procurement.purchase_request", EntityId, UserId);

        Assert.True(invoked);
        Assert.Equal(policyResult, allowed);
    }

    [Fact]
    public async Task MultipleMatchingPolicies_DeniesIfAnyDenies()
    {
        using var provider = BuildProvider(services =>
        {
            services.AddScoped<IProjectVisibilityService>(_ => new StubProjectVisibility(allow: false));
            services.AddScoped<IFileLinkedRecordAccessPolicy>(_ =>
                new StubPolicy("docs.document_revision", (_, _, _, _) => Task.FromResult(true)));
            services.AddScoped<IFileLinkedRecordAccessPolicy>(_ =>
                new StubPolicy("docs.document_revision", (_, _, _, _) => Task.FromResult(false)));
        });

        var checker = provider.GetRequiredService<PostgresFileAccessChecker>();

        var allowed = await checker.CanReadLinkedRecordAsync(
            TenantId, "docs.document_revision", EntityId, UserId);

        Assert.False(allowed);
    }

    [Fact]
    public async Task ThrowingPolicy_ReturnsFalseFailClosed()
    {
        using var provider = BuildProvider(services =>
        {
            services.AddScoped<IProjectVisibilityService>(_ => new StubProjectVisibility(allow: true));
            services.AddScoped<IFileLinkedRecordAccessPolicy>(_ =>
                new StubPolicy("cost.budget", (_, _, _, _) =>
                    throw new InvalidOperationException("simulated policy failure")));
        });

        var checker = provider.GetRequiredService<PostgresFileAccessChecker>();

        var allowed = await checker.CanReadLinkedRecordAsync(TenantId, "cost.budget", EntityId, UserId);

        Assert.False(allowed);
    }

    [Fact]
    public async Task EmptyIdentifiers_ReturnFalse()
    {
        using var provider = BuildProvider(services =>
            services.AddScoped<IProjectVisibilityService>(_ => new StubProjectVisibility(allow: true)));

        var checker = provider.GetRequiredService<PostgresFileAccessChecker>();

        Assert.False(await checker.CanReadLinkedRecordAsync(Guid.Empty, "project", EntityId, UserId));
        Assert.False(await checker.CanReadLinkedRecordAsync(TenantId, "project", Guid.Empty, UserId));
        Assert.False(await checker.CanReadLinkedRecordAsync(TenantId, "project", EntityId, Guid.Empty));
        Assert.False(await checker.CanReadLinkedRecordAsync(TenantId, "   ", EntityId, UserId));
    }

    [Fact]
    public async Task TaskEntityType_WithoutPolicy_FailsClosed()
    {
        using var provider = BuildProvider(services =>
            services.AddScoped<IProjectVisibilityService>(_ => new StubProjectVisibility(allow: true)));

        var checker = provider.GetRequiredService<PostgresFileAccessChecker>();

        Assert.False(await checker.CanReadLinkedRecordAsync(TenantId, "task", EntityId, UserId));
        Assert.False(await checker.CanReadLinkedRecordAsync(TenantId, "platform.task", EntityId, UserId));
    }

    private static ServiceProvider BuildProvider(Action<ServiceCollection> configure)
    {
        var services = new ServiceCollection();
        services.AddSingleton<PostgresFileAccessChecker>();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        configure(services);
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    private sealed class StubProjectVisibility(bool allow, Action? onCheck = null) : IProjectVisibilityService
    {
        public Task<ProjectVisibilityScope> GetVisibilityAsync(
            Guid tenantId,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            onCheck?.Invoke();
            return Task.FromResult(new ProjectVisibilityScope(allow, new HashSet<Guid>()));
        }

        public Task<bool> CanAccessProjectAsync(
            Guid tenantId,
            Guid userId,
            Guid projectId,
            CancellationToken cancellationToken = default)
        {
            onCheck?.Invoke();
            return Task.FromResult(allow);
        }
    }

    private sealed class StubPolicy(
        string handledEntityType,
        Func<Guid, string, Guid, Guid, Task<bool>> handler) : IFileLinkedRecordAccessPolicy
    {
        public bool CanHandle(string entityType) =>
            string.Equals(entityType, handledEntityType, StringComparison.OrdinalIgnoreCase);

        public Task<bool> CanReadAsync(
            Guid tenantId,
            string entityType,
            Guid entityId,
            Guid userId,
            CancellationToken cancellationToken = default) =>
            handler(tenantId, entityType, entityId, userId);
    }

    private sealed class TestTenantSetter : ITenantSetter
    {
        public Guid? CurrentTenant { get; private set; }

        public void SetTenant(TenantId tenantId) => CurrentTenant = tenantId.Value;

        public void Clear() => CurrentTenant = null;

        public IDisposable BeginScope(TenantId tenantId)
        {
            var previous = CurrentTenant;
            CurrentTenant = tenantId.Value;
            return new Scope(() => CurrentTenant = previous);
        }

        private sealed class Scope(Action restore) : IDisposable
        {
            public void Dispose() => restore();
        }
    }
}
