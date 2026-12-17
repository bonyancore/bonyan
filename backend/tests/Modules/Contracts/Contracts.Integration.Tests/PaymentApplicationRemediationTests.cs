using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Consumers;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Contracts.Integration.Tests;

public sealed class PaymentApplicationRemediationTests
{
    private static readonly Guid TenantGuid = Guid.Parse("11111111-2222-3333-4444-555555555501");
    private static readonly TenantId Tenant = new(TenantGuid);
    private static readonly Guid ProjectId = Guid.Parse("22222222-3333-4444-5555-666666666601");
    private static readonly Guid PartyId = Guid.Parse("33333333-4444-5555-6666-777777777701");
    private static readonly Guid WorkPackageId = Guid.Parse("44444444-5555-6666-7777-888888888801");
    private static readonly Guid QsUser = Guid.Parse("55555555-6666-7777-8888-999999999901");
    private static readonly Guid SuperintendentUser = Guid.Parse("55555555-6666-7777-8888-999999999902");
    private static readonly Guid ReviewerUser = Guid.Parse("55555555-6666-7777-8888-999999999903");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task MeasurementEndpoints_ReopenRequiresMeasurementEdit_ApplySuggestionsAndVerifyLineWork()
    {
        var dbName = $"con103_ms_{Guid.NewGuid():N}";
        await using var factory = new RemediationHttpFactory(dbName);
        var (contractId, sheetId, lineWithFactId, lineNoFactId) = await SeedSignedContractAndDraftSheetAsync(factory);

        using var suClient = CreateClient(factory, SuperintendentUser, [
            ContractsPermissions.MeasurementView,
            ContractsPermissions.MeasurementVerify
        ]);

        using var qsClient = CreateClient(factory, QsUser, [
            ContractsPermissions.MeasurementView,
            ContractsPermissions.MeasurementEdit
        ]);

        // 1. Apply-suggestions: superintendent (no Edit) -> 403; QS (Edit) -> 200
        var suApply = await suClient.PostAsJsonAsync($"/api/v1/measurement-sheets/{sheetId}/apply-suggestions", new ApplySuggestionsRequest());
        Assert.Equal(HttpStatusCode.Forbidden, suApply.StatusCode);

        var qsApply = await qsClient.PostAsJsonAsync($"/api/v1/measurement-sheets/{sheetId}/apply-suggestions", new ApplySuggestionsRequest());
        Assert.Equal(HttpStatusCode.OK, qsApply.StatusCode);
        var applied = await qsApply.Content.ReadFromJsonAsync<List<MeasurementLineDto>>();
        Assert.NotNull(applied);
        Assert.Single(applied!);
        Assert.Equal(lineWithFactId, applied[0].Id);
        Assert.Equal(25m, applied[0].CurrentQty);

        // 2. Verify single line: QS (no Verify) -> 403; SU on line without fact -> 422 no_executed_fact; SU on line with fact -> 200
        var qsVerifyLine = await qsClient.PostAsync($"/api/v1/measurement-sheets/{sheetId}/lines/{lineWithFactId}/verify", null);
        Assert.Equal(HttpStatusCode.Forbidden, qsVerifyLine.StatusCode);

        var suNoFact = await suClient.PostAsync($"/api/v1/measurement-sheets/{sheetId}/lines/{lineNoFactId}/verify", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, suNoFact.StatusCode);

        var suVerifyLine = await suClient.PostAsync($"/api/v1/measurement-sheets/{sheetId}/lines/{lineWithFactId}/verify", null);
        Assert.Equal(HttpStatusCode.OK, suVerifyLine.StatusCode);
        var verifiedLine = await suVerifyLine.Content.ReadFromJsonAsync<MeasurementLineDto>();
        Assert.True(verifiedLine!.IsVerified);

        // 3. Verify whole sheet with SU, then test /reopen authorization (Finding #1):
        //    SU (MeasurementVerify only) -> 403 Forbidden; QS (MeasurementEdit) -> 200 OK
        var verifySheet = await suClient.PostAsJsonAsync($"/api/v1/measurement-sheets/{sheetId}/verify", new VerifyMeasurementSheetRequest());
        Assert.Equal(HttpStatusCode.OK, verifySheet.StatusCode);

        var suReopen = await suClient.PostAsync($"/api/v1/measurement-sheets/{sheetId}/reopen", null);
        Assert.Equal(HttpStatusCode.Forbidden, suReopen.StatusCode);

        var qsReopen = await qsClient.PostAsync($"/api/v1/measurement-sheets/{sheetId}/reopen", null);
        Assert.Equal(HttpStatusCode.OK, qsReopen.StatusCode);
        var reopened = await qsReopen.Content.ReadFromJsonAsync<MeasurementSheetDto>();
        Assert.Equal("draft", reopened!.Status);

        Assert.NotEqual(Guid.Empty, contractId);
    }

    [Fact]
    public async Task RecalculateEndpoint_EnforcesIfMatch_MissingStaleValidAndConcurrent()
    {
        var dbName = $"con103_recalc_{Guid.NewGuid():N}";
        await using var factory = new RemediationHttpFactory(dbName);
        var (_, _, appId) = await SeedDraftApplicationAsync(factory);

        using var qsClient = CreateClient(factory, QsUser, [
            ContractsPermissions.PaymentApplicationView,
            ContractsPermissions.PaymentApplicationUpdate,
            ContractsPermissions.AmountsView
        ]);

        // 1. Missing If-Match -> 428 Precondition Required
        var missingRes = await qsClient.PostAsync($"/api/v1/payment-applications/{appId}/recalculate", null);
        Assert.Equal(HttpStatusCode.PreconditionRequired, missingRes.StatusCode);

        // 2. Stale If-Match -> 412 Precondition Failed
        using var staleReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/payment-applications/{appId}/recalculate");
        staleReq.Headers.TryAddWithoutValidation("If-Match", "\"999\"");
        var staleRes = await qsClient.SendAsync(staleReq);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleRes.StatusCode);

        // 3. Read current ETag, then call recalculate with matching If-Match -> 200 OK & bumped ETag
        var getRes = await qsClient.GetAsync($"/api/v1/payment-applications/{appId}");
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
        var etag1 = getRes.Headers.ETag!.Tag;

        using var okReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/payment-applications/{appId}/recalculate");
        okReq.Headers.TryAddWithoutValidation("If-Match", etag1);
        var okRes = await qsClient.SendAsync(okReq);
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        var etag2 = okRes.Headers.ETag!.Tag;
        Assert.NotEqual(etag1, etag2);

        // 4. Concurrent modification simulation: re-using etag1 after etag2 was committed -> 412 Precondition Failed
        using var concurrentReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/payment-applications/{appId}/recalculate");
        concurrentReq.Headers.TryAddWithoutValidation("If-Match", etag1);
        var concurrentRes = await qsClient.SendAsync(concurrentReq);
        Assert.Equal(HttpStatusCode.PreconditionFailed, concurrentRes.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task ApprovalOutcomeConsumer_RejectsNullOrEmptyActorId_AndLeavesApplicationUnchanged(string? rawActorId)
    {
        var dbName = $"con103_consumer_{Guid.NewGuid():N}";
        await using var factory = new RemediationHttpFactory(dbName);
        var (_, _, appId) = await SeedDraftApplicationAsync(factory, moveToPendingReview: true);

        Guid? actorId = rawActorId is null ? null : Guid.Parse(rawActorId);
        var envelope = new EventEnvelope<ApprovalOutcomeEvent>(
            EventId: Guid.NewGuid(),
            Type: ApprovalOutcomeEvent.ApprovedEventType,
            OccurredAt: Now,
            TenantId: TenantGuid,
            ProjectId: ProjectId,
            ActorId: actorId,
            CorrelationId: Guid.NewGuid(),
            CausationId: null,
            Payload: new ApprovalOutcomeEvent(
                Id: Guid.NewGuid(),
                RecordType: ContractsApprovalRecordTypes.PaymentApplication,
                RecordId: appId,
                Status: "approved",
                Amount: 25_000m,
                Currency: "EGP"));

        var consumer = new ContractsApprovalOutcomeConsumer(
            new ThrowingOrDummyEventStore(),
            new DummyTenantSetter(),
            TimeProvider.System,
            NullLogger<ContractsApprovalOutcomeConsumer>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => consumer.HandleAsync(envelope, CancellationToken.None));
        Assert.Contains("ActorId", ex.Message, StringComparison.Ordinal);

        // Verify application remains untouched in PendingReview with ReviewedBy == null
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
        var app = await db.PaymentApplications.AsNoTracking().SingleAsync(a => a.Id == appId);
        Assert.Equal(ApplicationStatus.PendingReview, app.Status);
        Assert.Null(app.ReviewedBy);
    }

    [Fact]
    public async Task CancelAndReplace_And_ReviseAsyncHardening_And_ReopenWithReturnedApp()
    {
        var dbName = $"con103_lifecycle_{Guid.NewGuid():N}";
        await using var factory = new RemediationHttpFactory(dbName);
        var (contractId, sheetId, appId) = await SeedDraftApplicationAsync(factory);

        using var scope = factory.Services.CreateScope();
        var paService = scope.ServiceProvider.GetRequiredService<IPaymentApplicationService>();
        var msService = scope.ServiceProvider.GetRequiredService<IMeasurementService>();

        // 1. Duplicate active application is rejected (409 ApplicationOpenExists)
        var dupRes = await paService.CreateAsync(contractId, QsUser, new CreatePaymentApplicationRequest(sheetId), false, true);
        Assert.True(dupRes.IsFailure);

        // 2. Cancel first application -> unlocks sheet -> replacement for same contract & period succeeds
        var cancelRes = await paService.CancelAsync(appId, QsUser, new CancelPaymentApplicationRequest("Superseded"), true);
        Assert.True(cancelRes.IsSuccess);
        Assert.Equal("cancelled", cancelRes.Value.Status);

        var replaceRes = await paService.CreateAsync(contractId, QsUser, new CreatePaymentApplicationRequest(sheetId), false, true);
        Assert.True(replaceRes.IsSuccess);
        var app2 = replaceRes.Value;
        Assert.Equal(1, app2.PeriodNo);

        // 3. Reopen sheet while Draft app2 references it -> rejected
        var reopenWhileDraft = await msService.ReopenAsync(sheetId, QsUser);
        Assert.True(reopenWhileDraft.IsFailure);

        // 4. Advance app2: RequestReview -> Approve -> Submit -> Return (unlocks sheet back to Verified)
        Assert.True((await paService.RequestReviewAsync(app2.Id, QsUser, null, true)).IsSuccess);
        Assert.True((await paService.ApproveReviewAsync(app2.Id, ReviewerUser, null, true)).IsSuccess);
        Assert.True((await paService.SubmitAsync(app2.Id, QsUser, new SubmitPaymentApplicationRequest("portal"), true)).IsSuccess);
        Assert.True((await paService.ReturnAsync(app2.Id, ReviewerUser, new ReturnPaymentApplicationRequest("Fix line"), true)).IsSuccess);

        // 5. Reopen sheet when only Cancelled/Returned apps reference it -> succeeds (sheet becomes Draft)
        var reopenAfterReturn = await msService.ReopenAsync(sheetId, QsUser);
        Assert.True(reopenAfterReturn.IsSuccess);
        Assert.Equal("draft", reopenAfterReturn.Value.Status);

        // 6. ReviseAsync while sheet is Draft (non-verified) -> rejected with SheetNotVerified (409)
        var reviseUnverified = await paService.ReviseAsync(app2.Id, QsUser, null, true);
        Assert.True(reviseUnverified.IsFailure);
        Assert.Equal(ContractsErrorCodes.SheetNotVerified, reviseUnverified.Error.Code);

        // 7. Re-verify sheet -> ReviseAsync succeeds (RevisionNo = 1) & locks sheet
        Assert.True((await msService.VerifyAsync(sheetId, SuperintendentUser, new VerifyMeasurementSheetRequest())).IsSuccess);
        var rev1Res = await paService.ReviseAsync(app2.Id, QsUser, null, true);
        Assert.True(rev1Res.IsSuccess);
        Assert.Equal(1, rev1Res.Value.RevisionNo);
        Assert.Equal(app2.Id, rev1Res.Value.SupersedesId);

        // 8. Repeated ReviseAsync on the same Returned app2 -> rejected with ApplicationOpenExists (409, not 500)
        var revRepeat = await paService.ReviseAsync(app2.Id, QsUser, null, true);
        Assert.True(revRepeat.IsFailure);
        Assert.Equal(ContractsErrorCodes.ApplicationOpenExists, revRepeat.Error.Code);
    }

    private static async Task<(Guid ContractId, Guid SheetId, Guid LineWithFactId, Guid LineNoFactId)>
        SeedSignedContractAndDraftSheetAsync(RemediationHttpFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();

        var contract = ClientContract.CreateDraft(
            Tenant, ProjectId, "CT-2026-0010", PartyId, "Remediation Contract",
            ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(
                ContractValue: 100_000m,
                StartDate: new DateOnly(2026, 12, 1),
                CompletionDate: new DateOnly(2027, 12, 31),
                DefectsLiabilityMonths: 12,
                PaymentTermsDays: 30,
                AdvancePct: 10m,
                AdvanceRecoveryPct: 10m,
                RetentionPct: 10m,
                RetentionCapPct: 5m,
                VatRatePct: 14m),
            null, QsUser, Now).Value;

        var boq1 = BoqItem.Create(
            Tenant, contract.Id, null, "1.1", BoqItemKind.Item,
            "خرسانة", "Concrete", "m3", 100m, 1_000m, WorkPackageId, null, 1, null, QsUser, Now).Value;
        var boq2 = BoqItem.Create(
            Tenant, contract.Id, null, "1.2", BoqItemKind.Item,
            "حديد", "Rebar", "ton", 50m, 2_000m, WorkPackageId, null, 2, null, QsUser, Now).Value;

        contract.Sign(new DateOnly(2026, 12, 1), 200_000m, true, true, "test", QsUser, Now);

        var sheet = MeasurementSheet.Create(
            Tenant, contract.Id, "MS-0001", 1,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), QsUser, Now).Value;

        var lineWithFact = sheet.AddLine(boq1.Id, "m3", 0m, 0m, 25m, [Guid.CreateVersion7()], 100m);
        var lineNoFact = sheet.AddLine(boq2.Id, "ton", 0m, 0m, null, null, 50m);

        db.Contracts.Add(contract);
        db.BoqItems.AddRange(boq1, boq2);
        db.MeasurementSheets.Add(sheet);
        await db.SaveChangesAsync();

        return (contract.Id, sheet.Id, lineWithFact.Id, lineNoFact.Id);
    }

    private static async Task<(Guid ContractId, Guid SheetId, Guid AppId)> SeedDraftApplicationAsync(
        RemediationHttpFactory factory, bool moveToPendingReview = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();

        var contract = ClientContract.CreateDraft(
            Tenant, ProjectId, "CT-2026-0020", PartyId, "PA Remediation Contract",
            ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(
                ContractValue: 100_000m,
                StartDate: new DateOnly(2026, 12, 1),
                CompletionDate: new DateOnly(2027, 12, 31),
                DefectsLiabilityMonths: 12,
                PaymentTermsDays: 30,
                AdvancePct: 10m,
                AdvanceRecoveryPct: 10m,
                RetentionPct: 10m,
                RetentionCapPct: 5m,
                VatRatePct: 14m),
            null, QsUser, Now).Value;

        var boq = BoqItem.Create(
            Tenant, contract.Id, null, "1.1", BoqItemKind.Item,
            "خرسانة", "Concrete", "m3", 100m, 1_000m, WorkPackageId, null, 1, null, QsUser, Now).Value;

        contract.Sign(new DateOnly(2026, 12, 1), 100_000m, true, false, null, QsUser, Now);

        var sheet = MeasurementSheet.Create(
            Tenant, contract.Id, "MS-0001", 1,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), QsUser, Now).Value;
        var line = sheet.AddLine(boq.Id, "m3", 0m, 25m, 25m, [Guid.CreateVersion7()], 100m);
        sheet.Verify([line.Id], SuperintendentUser, Now);

        var app = PaymentApplication.CreateDraft(
            Tenant, contract.Id, ProjectId, "PA-0001", 0, 1, sheet.Id,
            sheet.PeriodStart, sheet.PeriodEnd, "EGP", contract.Versions.First(),
            10_000m, 0m, 0m, [(line, boq)], null, QsUser, Now).Value;

        sheet.LockForApplication(app.Id, QsUser, Now);
        if (moveToPendingReview)
        {
            app.RequestReview(QsUser, Now);
            app.AttachApprovalInstance(Guid.CreateVersion7());
        }

        db.Contracts.Add(contract);
        db.BoqItems.Add(boq);
        db.MeasurementSheets.Add(sheet);
        db.PaymentApplications.Add(app);
        await db.SaveChangesAsync();

        return (contract.Id, sheet.Id, app.Id);
    }

    private static HttpClient CreateClient(RemediationHttpFactory factory, Guid userId, string[] permissions)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString("D"));
        client.DefaultRequestHeaders.Add("X-Test-Tenant", TenantGuid.ToString("D"));
        client.DefaultRequestHeaders.Add("X-Test-Perms", string.Join(",", permissions));
        return client;
    }

    private sealed class RemediationHttpFactory(string dbName) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", "Host=127.0.0.1;Port=5432;Database=contracts_http_test;Username=app;Password=app_password");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<ContractsDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ContractsDbContext>>();
                services.RemoveAll<ContractsDbContext>();

                services.AddDbContext<ContractsDbContext>(opt =>
                    opt.UseInMemoryDatabase(dbName)
                       .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));

                services.RemoveAll<IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<PlatformDbContext>();
                services.AddDbContext<PlatformDbContext>(o => o.UseInMemoryDatabase($"{dbName}_platform"));

                services.RemoveAll<IAuthorizationContext>();
                services.AddScoped<IAuthorizationContext, TestAuthorizationContext>();

                services.RemoveAll<ITenantContext>();
                services.AddScoped<ITenantContext>(_ => new FixedTenant(Tenant));

                services.RemoveAll<IProjectVisibilityService>();
                services.AddScoped<IProjectVisibilityService>(_ => new AllowProjectVisibility());

                services.RemoveAll<IContractsPlatformGateway>();
                services.AddSingleton<IContractsPlatformGateway, FakePlatformGateway>();

                services.RemoveAll<IEntitlementService>();
                services.AddSingleton<IEntitlementService, AllowEntitlementService>();

                services.AddAuthentication(o =>
                {
                    o.DefaultAuthenticateScheme = "Test";
                    o.DefaultChallengeScheme = "Test";
                    o.DefaultForbidScheme = "Test";
                }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

                services.AddAuthorization(options =>
                {
                    var allPerms = new[]
                    {
                        ContractsPermissions.AmountsView,
                        ContractsPermissions.MeasurementView,
                        ContractsPermissions.MeasurementEdit,
                        ContractsPermissions.MeasurementVerify,
                        ContractsPermissions.MeasurementCorrect,
                        ContractsPermissions.PaymentApplicationView,
                        ContractsPermissions.PaymentApplicationCreate,
                        ContractsPermissions.PaymentApplicationUpdate,
                        ContractsPermissions.PaymentApplicationReview,
                        ContractsPermissions.PaymentApplicationSubmit,
                        ContractsPermissions.PaymentApplicationRecordCertification,
                        ContractsPermissions.PaymentApplicationSkipSequence
                    };
                    foreach (var perm in allPerms)
                    {
                        options.AddPolicy(perm, p => p.AddAuthenticationSchemes("Test").RequireClaim("perm", perm));
                    }
                });
            });
        }
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var userVal))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, userVal.ToString()),
                new("sub", userVal.ToString()),
                new("tid", Request.Headers["X-Test-Tenant"].ToString()),
                new("tenant_id", Request.Headers["X-Test-Tenant"].ToString())
            };

            if (Request.Headers.TryGetValue("X-Test-Perms", out var perms))
            {
                foreach (var p in perms.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    claims.Add(new Claim("perm", p));
                }
            }

            var identity = new ClaimsIdentity(claims, "Test");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
        }
    }

    private sealed class FixedTenant(TenantId id) : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => id;
    }

    private sealed class AllowProjectVisibility : IProjectVisibilityService
    {
        public Task<ProjectVisibilityScope> GetVisibilityAsync(Guid tenantId, Guid userId, CancellationToken ct = default) =>
            Task.FromResult(new ProjectVisibilityScope(true, new HashSet<Guid> { ProjectId }));
        public Task<bool> CanAccessProjectAsync(Guid tenantId, Guid userId, Guid projectId, CancellationToken ct = default) =>
            Task.FromResult(true);
    }

    private sealed class FakePlatformGateway : IContractsPlatformGateway
    {
        private int _seq;
        public Task<string> AllocateDocumentNumberAsync(DbConnection connection, DbTransaction transaction, string seriesCode, string recordType, Guid recordId, Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromResult($"{seriesCode}-{Interlocked.Increment(ref _seq):D4}");

        public Task<Result<Guid>> RequestApprovalAsync(DbConnection connection, DbTransaction transaction, string recordType, Guid actorId, Guid recordId, Guid projectId, decimal amount, string currency, string? recordNumber = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(Guid.CreateVersion7()));

        public Task<ApprovalInstanceDto?> GetApprovalAsync(Guid instanceId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ApprovalInstanceDto?>(null);

        public Task<Result<ApprovalInstanceDto>> DecideApprovalAsync(Guid instanceId, bool approve, string? comment, int expectedRowVersion, Guid actorId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<ApprovalInstanceDto>(Error.NotFound("approval.not_found", "Not found")));
    }

    private sealed class AllowEntitlementService : IEntitlementService
    {
        public Task<EffectiveEntitlementStatus> GetModuleStatusAsync(Guid tenantId, string moduleCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(EffectiveEntitlementStatus.Active);

        public Task<bool> IsEnabledAsync(Guid tenantId, string moduleCode, string? featureCode = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<EntitlementSnapshotDto> GetSnapshotAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EntitlementSnapshotDto(tenantId, "enterprise", 1, new DateOnly(2026, 12, 17), [], []));

        public Task<LimitCheckResultDto> CheckLimitAsync(Guid tenantId, string metric, decimal currentUsage, CancellationToken cancellationToken = default) =>
            Task.FromResult(new LimitCheckResultDto(metric, currentUsage, null, LimitCheckStatus.Allowed, 0m));

        public void InvalidateTenantCache(Guid tenantId) { }
    }

    private sealed class TestAuthorizationContext(IHttpContextAccessor httpContextAccessor) : IAuthorizationContext
    {
        private HashSet<string> GetPerms()
        {
            var header = httpContextAccessor.HttpContext?.Request.Headers["X-Test-Perms"].ToString() ?? string.Empty;
            return header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public Task<bool> HasPermissionAsync(Guid tenantId, Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(GetPerms().Contains(permissionCode));

        public Task<EffectivePermissionScope> GetPermissionScopeAsync(Guid tenantId, Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(GetPerms().Contains(permissionCode) ? EffectivePermissionScope.All : EffectivePermissionScope.None);

        public Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EffectiveAuthorizationSnapshot(
                [],
                GetPerms().ToDictionary(p => p, _ => FieldScope.All, StringComparer.OrdinalIgnoreCase)));

        public void InvalidateTenantCache(Guid tenantId) { }
    }

    private sealed class DummyTenantSetter : ITenantSetter
    {
        public void SetTenant(TenantId tenantId) { }
        public IDisposable BeginScope(TenantId tenantId) => new NoOp();
        private sealed class NoOp : IDisposable { public void Dispose() { } }
    }

    private sealed class ThrowingOrDummyEventStore : IProcessedEventStore
    {
        public Task<IConsumerTransactionContext> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IConsumerTransactionContext>(new DummyTxContext());
    }

    private sealed class DummyTxContext : IConsumerTransactionContext
    {
        public DbConnection? DbConnection => null;
        public DbTransaction? DbTransaction => null;
        public Task<bool> TryRecordProcessedAsync(string consumer, Guid eventId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
