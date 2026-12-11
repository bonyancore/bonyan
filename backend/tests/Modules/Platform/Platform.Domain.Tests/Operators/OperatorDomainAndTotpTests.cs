using System.Net;
using System.Text;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Notifications;
using Construction.Platform.Infrastructure.Operators;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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

    [Fact]
    public void UserInvitation_Lifecycle_Enforces_Hash_Expiry_Delivery_And_SingleUse()
    {
        var rawToken = UserInvitation.GenerateRawToken();
        Assert.True(rawToken.Length >= 32);

        var hash = UserInvitation.HashToken(rawToken);
        Assert.Equal(64, hash.Length);
        Assert.NotEqual(rawToken, hash);
        Assert.Equal(hash, UserInvitation.HashToken(rawToken));

        var now = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
        var inv = UserInvitation.Create(
            Guid.CreateVersion7(),
            TenantId.From(Guid.CreateVersion7()),
            Guid.CreateVersion7(),
            hash,
            now,
            now.AddDays(7));

        Assert.True(inv.IsUsable(now.AddHours(1)));
        Assert.False(inv.IsDeliveredAndValid(now.AddHours(1)));
        Assert.False(inv.IsUsable(now.AddDays(8)));

        inv.MarkDelivered(now.AddMinutes(1), "re_msg_1");
        Assert.True(inv.IsDeliveredAndValid(now.AddHours(1)));
        Assert.False(inv.IsDeliveredAndValid(now.AddDays(8)));

        inv.MarkAccepted(now.AddHours(2));
        Assert.False(inv.IsUsable(now.AddHours(3)));
        Assert.False(inv.IsDeliveredAndValid(now.AddHours(3)));
        Assert.Throws<DomainRuleViolation>(() => inv.MarkAccepted(now.AddHours(4)));
        inv.Revoke(now.AddHours(4));
        Assert.Null(inv.RevokedAt);

        var revocable = UserInvitation.Create(
            Guid.CreateVersion7(),
            TenantId.From(Guid.CreateVersion7()),
            Guid.CreateVersion7(),
            UserInvitation.HashToken(UserInvitation.GenerateRawToken()),
            now,
            now.AddDays(7));
        revocable.Revoke(now.AddHours(1));
        Assert.NotNull(revocable.RevokedAt);
        Assert.False(revocable.IsUsable(now.AddHours(2)));
        Assert.Throws<DomainRuleViolation>(() => revocable.MarkAccepted(now.AddHours(2)));
    }

    [Fact]
    public void InvitationOptions_BuildAcceptUrl_Uses_UrlFragment_Never_QueryString()
    {
        var options = new InvitationOptions
        {
            FrontendBaseUrl = "https://demo.bonyan.app/"
        };

        var url = options.BuildAcceptUrl("en", "abc+123/xyz==");
        Assert.StartsWith("https://demo.bonyan.app/en/accept-invitation#token=", url, StringComparison.Ordinal);
        Assert.DoesNotContain("?token=", url, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("abc+123/xyz=="), url, StringComparison.Ordinal);

        var arUrl = options.BuildAcceptUrl("ar", "tok");
        Assert.StartsWith("https://demo.bonyan.app/ar/accept-invitation#token=", arUrl, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InMemoryEntitlementService_CheckLimitAsync_Returns_Unlimited_For_Included_Modules()
    {
        var svc = new InMemoryEntitlementService();
        var tenantId = Guid.CreateVersion7();
        svc.SetModule(tenantId, "planning", EffectiveEntitlementStatus.Active);

        var check = await svc.CheckLimitAsync(tenantId, "max_users", currentUsage: 999_999);
        Assert.Equal(LimitCheckStatus.Allowed, check.Status);
        Assert.Null(check.Limit);
        Assert.Equal(999_999, check.CurrentUsage);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequest = request;
            if (request.Content is not null)
            {
                LastRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return await handler(request, cancellationToken);
        }
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }

    [Fact]
    public async Task ResendEmailSender_Sends_Expected_Http_Request_And_Parses_MessageId()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"id":"re_test_12345"}""", Encoding.UTF8, "application/json")
            }));

        using var httpClient = new HttpClient(handler);
        var opts = Options.Create(new ResendOptions
        {
            ApiKey = "re_fake_api_key_value",
            ApiBaseUrl = "https://api.resend.com/",
            SenderEmail = "onboarding@resend.dev",
            SenderName = "Bonyan"
        });

        using var sender = new ResendEmailSender(opts, NullLogger<ResendEmailSender>.Instance, httpClient);
        var result = await sender.SendAsync(new EmailMessage(
            "recipient@example.invalid",
            "Welcome to Bonyan",
            "<p>Hello</p>",
            "Hello plain"));

        Assert.True(result.Accepted);
        Assert.Equal("re_test_12345", result.ProviderMessageId);
        Assert.Null(result.ErrorClass);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("https://api.resend.com/emails", handler.LastRequest.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.LastRequest.Headers.Authorization!.Scheme);
        Assert.Equal("re_fake_api_key_value", handler.LastRequest.Headers.Authorization.Parameter);

        using var payload = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("Bonyan <onboarding@resend.dev>", payload.RootElement.GetProperty("from").GetString());
        Assert.Equal("recipient@example.invalid", payload.RootElement.GetProperty("to")[0].GetString());
        Assert.Equal("Welcome to Bonyan", payload.RootElement.GetProperty("subject").GetString());
        Assert.Equal("<p>Hello</p>", payload.RootElement.GetProperty("html").GetString());
        Assert.Equal("Hello plain", payload.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task ResendEmailSender_Fails_Closed_On_HttpError_Timeout_NetworkError_And_MissingConfig_Without_Leaking_Secrets()
    {
        const string fakeApiKey = "re_super_secret_key_never_log";
        const string fakeToken = "raw-invitation-token-never-log-999";
        var msg = new EmailMessage(
            "recipient@example.invalid",
            "Invite",
            $"<a href=\"https://app.example/en/accept-invitation#token={fakeToken}\">Accept</a>",
            $"https://app.example/en/accept-invitation#token={fakeToken}");

        // 1. Missing config -> resend_not_configured, zero HTTP calls
        var unusedHandler = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("Should not call HTTP"));
        using (var httpClient = new HttpClient(unusedHandler))
        using (var unconfigured = new ResendEmailSender(
            Options.Create(new ResendOptions { ApiKey = fakeApiKey, SenderEmail = string.Empty }),
            NullLogger<ResendEmailSender>.Instance,
            httpClient))
        {
            var res = await unconfigured.SendAsync(msg);
            Assert.False(res.Accepted);
            Assert.Equal("resend_not_configured", res.ErrorClass);
            Assert.Equal(0, unusedHandler.CallCount);
        }

        // 2. HTTP 403 rejection -> resend_http_403 and logs never contain API key or raw token
        var logger = new ListLogger<ResendEmailSender>();
        var rejectHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("""{"message":"Forbidden"}""", Encoding.UTF8, "application/json")
            }));
        using (var httpClient = new HttpClient(rejectHandler))
        using (var sender = new ResendEmailSender(
            Options.Create(new ResendOptions { ApiKey = fakeApiKey, SenderEmail = "onboarding@resend.dev" }),
            logger,
            httpClient))
        {
            var res = await sender.SendAsync(msg);
            Assert.False(res.Accepted);
            Assert.Null(res.ProviderMessageId);
            Assert.Equal("resend_http_403", res.ErrorClass);
        }

        Assert.NotEmpty(logger.Messages);
        Assert.All(logger.Messages, m =>
        {
            Assert.DoesNotContain(fakeApiKey, m, StringComparison.Ordinal);
            Assert.DoesNotContain(fakeToken, m, StringComparison.Ordinal);
        });

        // 3. Timeout -> resend_timeout
        var timeoutHandler = new StubHttpMessageHandler((_, _) => throw new TaskCanceledException("Simulated timeout"));
        using (var httpClient = new HttpClient(timeoutHandler))
        using (var sender = new ResendEmailSender(
            Options.Create(new ResendOptions { ApiKey = fakeApiKey, SenderEmail = "onboarding@resend.dev" }),
            NullLogger<ResendEmailSender>.Instance,
            httpClient))
        {
            var res = await sender.SendAsync(msg);
            Assert.False(res.Accepted);
            Assert.Equal("resend_timeout", res.ErrorClass);
        }

        // 4. Network error -> resend_network_error
        var networkHandler = new StubHttpMessageHandler((_, _) => throw new HttpRequestException("Simulated DNS failure"));
        using (var httpClient = new HttpClient(networkHandler))
        using (var sender = new ResendEmailSender(
            Options.Create(new ResendOptions { ApiKey = fakeApiKey, SenderEmail = "onboarding@resend.dev" }),
            NullLogger<ResendEmailSender>.Instance,
            httpClient))
        {
            var res = await sender.SendAsync(msg);
            Assert.False(res.Accepted);
            Assert.Equal("resend_network_error", res.ErrorClass);
        }
    }

    [Fact]
    public void PlatformInfrastructureRegistration_Registers_ResendEmailSender_Or_Unavailable_And_Blocks_TestSender_In_Production()
    {
        static ServiceProvider BuildProvider(string environmentName, Dictionary<string, string?> values)
        {
            values.TryAdd("ConnectionStrings:Default", "Host=localhost;Database=test;Username=app;Password=test");
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(values)
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IHostEnvironment>(new FakeHostEnvironment(environmentName));
            services.AddPlatformInfrastructure(config);
            return services.BuildServiceProvider();
        }

        // 1. No API key -> registers fail-closed UnavailableEmailSender
        using (var sp = BuildProvider(Environments.Development, new Dictionary<string, string?>()))
        {
            Assert.IsType<UnavailableEmailSender>(sp.GetRequiredService<IEmailSender>());
        }

        // 2. Development with API key + onboarding@resend.dev -> registers ResendEmailSender and passes validation
        using (var sp = BuildProvider(Environments.Development, new Dictionary<string, string?>
        {
            ["Notifications:Resend:ApiKey"] = "re_dev_key",
            ["Notifications:Resend:SenderEmail"] = "onboarding@resend.dev",
            ["Notifications:Resend:SenderName"] = "Bonyan"
        }))
        {
            Assert.IsType<ResendEmailSender>(sp.GetRequiredService<IEmailSender>());
            var opts = sp.GetRequiredService<IOptions<ResendOptions>>().Value;
            Assert.Equal("onboarding@resend.dev", opts.SenderEmail);
            Assert.Equal("Bonyan", opts.SenderName);
        }

        // 3. Production with onboarding@resend.dev -> rejected by options validation
        using (var sp = BuildProvider(Environments.Production, new Dictionary<string, string?>
        {
            ["Notifications:Resend:ApiKey"] = "re_prod_key",
            ["Notifications:Resend:SenderEmail"] = "onboarding@resend.dev",
            ["Identity:JwtSigningKey"] = "ProdJwtSigningKeyAtLeast32BytesLong!!",
            ["Identity:MfaEncryptionKey"] = "ProdMfaEncryptionKeyAtLeast32Bytes!!"
        }))
        {
            Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<ResendOptions>>().Value);
        }

        // 4. Production with verified custom domain sender -> succeeds
        using (var sp = BuildProvider(Environments.Production, new Dictionary<string, string?>
        {
            ["Notifications:Resend:ApiKey"] = "re_prod_key",
            ["Notifications:Resend:SenderEmail"] = "no-reply@bonyan.app",
            ["Identity:JwtSigningKey"] = "ProdJwtSigningKeyAtLeast32BytesLong!!",
            ["Identity:MfaEncryptionKey"] = "ProdMfaEncryptionKeyAtLeast32Bytes!!"
        }))
        {
            Assert.IsType<ResendEmailSender>(sp.GetRequiredService<IEmailSender>());
            var opts = sp.GetRequiredService<IOptions<ResendOptions>>().Value;
            Assert.Equal("no-reply@bonyan.app", opts.SenderEmail);
        }
    }
}
