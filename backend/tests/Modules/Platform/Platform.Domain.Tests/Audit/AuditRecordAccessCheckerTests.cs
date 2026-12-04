using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Audit;
using Xunit;

namespace Construction.Platform.Domain.Tests.Audit;

public sealed class AuditRecordAccessCheckerTests
{
    [Fact]
    public async Task CompositeChecker_FailsClosedForUnregisteredEntityType()
    {
        var auth = new FakeAuthorizationContext("platform.users.view", "platform.roles.view");
        var composite = new CompositeAuditRecordAccessChecker([new PlatformAuditRecordAccessChecker(auth)]);

        var allowed = await composite.CanReadRecordAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "procurement.purchase_request",
            Guid.NewGuid());

        Assert.False(allowed);
    }

    [Theory]
    [InlineData("user", "platform.users.view", true)]
    [InlineData("user", "platform.roles.view", false)]
    [InlineData("role", "platform.roles.view", true)]
    [InlineData("role_permission", "platform.roles.view", true)]
    [InlineData("file", "platform.files.view", true)]
    [InlineData("number_series", "platform.settings.view", true)]
    [InlineData("number_series", "platform.users.view", false)]
    public async Task PlatformChecker_EnforcesEntityReadPermission(
        string entityType,
        string grantedPermission,
        bool expectedAllowed)
    {
        var auth = new FakeAuthorizationContext(grantedPermission);
        var composite = new CompositeAuditRecordAccessChecker([new PlatformAuditRecordAccessChecker(auth)]);

        var allowed = await composite.CanReadRecordAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            entityType,
            Guid.NewGuid());

        Assert.Equal(expectedAllowed, allowed);
    }

    private sealed class FakeAuthorizationContext(params string[] permissions) : IAuthorizationContext
    {
        private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

        public Task<bool> HasPermissionAsync(
            Guid tenantId,
            Guid userId,
            string permissionCode,
            CancellationToken cancellationToken = default)
            => Task.FromResult(_permissions.Contains(permissionCode));

        public Task<EffectivePermissionScope> GetPermissionScopeAsync(
            Guid tenantId,
            Guid userId,
            string permissionCode,
            CancellationToken cancellationToken = default)
            => Task.FromResult(_permissions.Contains(permissionCode) ? EffectivePermissionScope.All : EffectivePermissionScope.None);

        public Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(
            Guid tenantId,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            var dict = _permissions.ToDictionary(p => p, _ => FieldScope.All, StringComparer.Ordinal);
            return Task.FromResult(new EffectiveAuthorizationSnapshot(
                RoleCodes: Array.Empty<string>(),
                Permissions: dict));
        }

        public void InvalidateTenantCache(Guid tenantId)
        {
        }
    }
}
