using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Operators;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Platform.Domain.Tests.Operators;

public sealed class OperatorDomainAndTotpTests
{
    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public void TotpService_Generates_Verifies_And_Blocks_Replay()
    {
        var totp = new TotpService();
        var secret = TotpService.GenerateSecret();
        var base32 = TotpService.ToBase32(secret);
        Assert.False(string.IsNullOrWhiteSpace(base32));

        var uri = TotpService.BuildOtpAuthUri("admin@bonyan.example", base32);
        Assert.StartsWith("otpauth://totp/", uri, StringComparison.Ordinal);

        var now = new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero);
        var currentStep = now.ToUnixTimeSeconds() / 30;
        var code = TotpService.ComputeTotp(secret, currentStep);

        Assert.True(TotpService.TryVerifyCode(secret, code, now, lastUsedStep: null, out var matchedStep));
        Assert.Equal(currentStep, matchedStep);

        // Same step cannot be replayed once recorded
        Assert.False(TotpService.TryVerifyCode(secret, code, now, lastUsedStep: matchedStep, out _));
    }

    [Fact]
    public void TotpService_Encrypts_And_Decrypts_Secret_With_Aes256Gcm()
    {
        var options = new OperatorMfaOptions { MfaEncryptionKey = "ProdStrong32ByteKeyForMfaAes256Gcm!!" };
        var key = options.ResolveAes256Key(new FakeHostEnvironment(Environments.Production));

        var secret = TotpService.GenerateSecret();
        var encrypted = TotpService.EncryptSecret(secret, key);
        var decrypted = TotpService.DecryptSecret(encrypted, key);

        Assert.Equal(secret, decrypted);
    }

    [Fact]
    public void OperatorMfaOptions_Fails_Closed_Outside_Development_When_Key_Missing()
    {
        var options = new OperatorMfaOptions { MfaEncryptionKey = string.Empty };
        Assert.Throws<InvalidOperationException>(() =>
            options.ResolveAes256Key(new FakeHostEnvironment(Environments.Production)));
    }

    [Fact]
    public void OperatorPermissionCatalog_Enforces_Least_Privilege_Role_Matrix()
    {
        var superAdminPerms = OperatorPermissionCatalog.GetPermissionsForRoles([OperatorPermissionCatalog.RoleSuperAdmin]);
        Assert.Contains(OperatorPermissionCatalog.TenantRead, superAdminPerms);
        Assert.Contains(OperatorPermissionCatalog.TenantCreate, superAdminPerms);
        Assert.Contains(OperatorPermissionCatalog.EntitlementGrant, superAdminPerms);
        Assert.Contains(OperatorPermissionCatalog.CatalogManage, superAdminPerms);

        var salesPerms = OperatorPermissionCatalog.GetPermissionsForRoles([OperatorPermissionCatalog.RoleSales]);
        Assert.Contains(OperatorPermissionCatalog.TenantRead, salesPerms);
        Assert.Contains(OperatorPermissionCatalog.TenantCreate, salesPerms);
        Assert.Contains(OperatorPermissionCatalog.EntitlementGrant, salesPerms);
        Assert.DoesNotContain(OperatorPermissionCatalog.CatalogManage, salesPerms);

        foreach (var readOnlyRole in new[]
        {
            OperatorPermissionCatalog.RoleSupport,
            OperatorPermissionCatalog.RoleFde,
            OperatorPermissionCatalog.RoleFinance
        })
        {
            var perms = OperatorPermissionCatalog.GetPermissionsForRoles([readOnlyRole]);
            Assert.Equal([OperatorPermissionCatalog.TenantRead], perms);
        }
    }

    [Fact]
    public void Tenant_Provisioning_And_Plan_Transitions_Enforce_Domain_Rules()
    {
        var tenant = Tenant.Create(
            Guid.CreateVersion7(),
            "acme-co",
            "شركة أكمي",
            "Acme Co",
            "starter",
            "EGP",
            "Africa/Cairo",
            "ar",
            "EG");

        Assert.Equal("provisioning", tenant.Status);
        tenant.Activate("active");
        Assert.Equal("active", tenant.Status);

        Assert.Throws<DomainRuleViolation>(() => tenant.Activate("active"));

        tenant.SetPlan("growth");
        Assert.Equal("growth", tenant.PlanCode);
    }

    [Fact]
    public void PlanDowngradeReview_Only_Applies_From_PendingConfirmation()
    {
        var now = DateTimeOffset.UtcNow;
        var review = PlanDowngradeReview.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "growth",
            "starter",
            DowngradeReviewStatus.PendingConfirmation,
            "Cost optimization",
            Guid.CreateVersion7(),
            now,
            now.AddHours(24));

        review.MarkApplied(Guid.CreateVersion7(), now.AddMinutes(5));
        Assert.Equal(DowngradeReviewStatus.Applied, review.Status);

        Assert.Throws<DomainRuleViolation>(() => review.MarkApplied(Guid.CreateVersion7(), now.AddMinutes(6)));
    }

    private sealed class SpyPasswordHasher : IPasswordHasher
    {
        public int DummyCalls { get; private set; }

        public string HashPassword(string password) => "hash:" + password;
        public bool VerifyPassword(string password, string passwordHash) => passwordHash == "hash:" + password;
        public bool VerifyDummy()
        {
            DummyCalls++;
            return false;
        }
    }

    [Fact]
    public async Task OperatorAuthService_Calls_VerifyDummy_When_Email_Not_Found()
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new PlatformDbContext(options, new AsyncLocalTenantContext());

        var spyHasher = new SpyPasswordHasher();
        var auth = new OperatorAuthService(
            db,
            spyHasher,
            new TotpService(),
            new SystemClock(TimeProvider.System),
            Options.Create(new IdentityOptions { JwtSigningKey = IdentityOptions.DevelopmentDefaultSigningKey }),
            Options.Create(new OperatorMfaOptions()),
            new FakeHostEnvironment(Environments.Development));

        var enroll = await auth.EnrollMfaAsync(new OperatorMfaEnrollRequest("missing@bonyan.example", "pw"));
        Assert.True(enroll.IsFailure);
        Assert.Equal(PlatformErrorCodes.OperatorInvalidCredentials, enroll.Error.Code);

        var activate = await auth.ActivateMfaAsync(new OperatorMfaActivateRequest("missing@bonyan.example", "pw", "123456"));
        Assert.True(activate.IsFailure);
        Assert.Equal(PlatformErrorCodes.OperatorInvalidCredentials, activate.Error.Code);

        var login = await auth.LoginAsync(new OperatorLoginRequest("missing@bonyan.example", "pw", "123456"));
        Assert.True(login.IsFailure);
        Assert.Equal(PlatformErrorCodes.OperatorInvalidCredentials, login.Error.Code);

        Assert.Equal(3, spyHasher.DummyCalls);
    }
}
