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
        var auth = new FakeAuthorizationContext("platform.user.view", "platform.role.view");
        var composite = new CompositeAuditRecordAccessChecker([new PlatformAuditRecordAccessChecker(auth)]);

        var allowed = await composite.CanReadRecordAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "procurement.purchase_request",
            Guid.NewGuid());

        Assert.False(allowed);
    }

    [Theory]
    [InlineData("user", "platform.user.view", true)]
    [InlineData("user", "platform.role.view", false)]
    [InlineData("role", "platform.role.view", true)]
    [InlineData("role_permission", "platform.role.view", true)]
    [InlineData("file", "platform.file.view", true)]
    [InlineData("file", "platform.user.view", false)]
    [InlineData("number_series", "platform.number_series.view", true)]
    [InlineData("number_series", "platform.user.view", false)]
    [InlineData("project_member", "platform.project_member.manage", true)]
    [InlineData("project_member", "platform.user.view", false)]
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
