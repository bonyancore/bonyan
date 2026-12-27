using System;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Claims;
using Construction.Api;
using Construction.Api.Health;
using Construction.Api.Observability;
using Construction.Api.Tenancy;
using Construction.Api.Users;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Modules;
using Construction.Platform.Core.Application.Outbox;
using Construction.Platform.Infrastructure.Application;
using Construction.Platform.Contracts;
using Construction.Platform.Api.RateLimiting;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Notifications;
using Construction.Reporting.Core.Application;
using Construction.Web;
using Construction.Web.Errors;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    });
}

builder.Services.AddApiObservability(builder.Configuration);
builder.Services.AddSingleton<IDatabaseReadinessCheck, PostgresDatabaseReadinessCheck>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, ClaimsPrincipalTenantContext>();
builder.Services.AddScoped<IUserContext, ClaimsPrincipalUserContext>();
builder.Services.AddSingleton<AsyncLocalTenantContext>();
builder.Services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());

// Test consumer and test probe
builder.Services.AddSingleton<MessagingTestProbe>();
builder.Services.AddScoped<TestConsumer>();

builder.Services.AddWebInfrastructure(builder.Configuration);
builder.Services.AddAppModules(builder.Configuration);

// PLT-106: Authentication & JWT Bearer configuration. In Development, falls back to DevHeaderAuthenticationHandler if bearer token is missing.
// PLT-111: OperatorBearer scheme validates aud=operator JWTs exclusively (DevHeaderAuthenticationHandler never applies to /operator/v1/*).
builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer()
    .AddJwtBearer(Construction.Platform.Infrastructure.Operators.OperatorJwtDefaults.Scheme)
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DevHeaderAuthenticationHandler>(
        DevHeaderAuthenticationHandler.SchemeName,
        _ => { });

static Task ValidateSingleGuidSubjectClaim(
    Microsoft.AspNetCore.Authentication.JwtBearer.TokenValidatedContext context,
    string failureMessage)
{
    var subjectClaims = context.Principal?.FindAll("sub").ToList();
    if (subjectClaims is null
        || subjectClaims.Count != 1
        || string.IsNullOrWhiteSpace(subjectClaims[0].Value)
        || !Guid.TryParse(subjectClaims[0].Value, out var subjectId)
        || subjectId == Guid.Empty)
    {
        context.Fail(failureMessage);
    }

    return Task.CompletedTask;
}

builder.Services.AddOptions<Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions>(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme)
    .Configure<Microsoft.Extensions.Options.IOptions<Construction.Platform.Infrastructure.Identity.IdentityOptions>, Microsoft.Extensions.Hosting.IHostEnvironment>(
        (jwtOptions, identityOptionsAccessor, env) =>
        {
            var identityOptions = identityOptionsAccessor.Value;
            jwtOptions.MapInboundClaims = false;
            jwtOptions.RequireHttpsMetadata = !env.IsDevelopment();
            jwtOptions.SaveToken = true;
            jwtOptions.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(identityOptions.JwtSigningKey)),
                ValidateIssuer = !string.IsNullOrWhiteSpace(identityOptions.Issuer),
                ValidIssuer = identityOptions.Issuer,
                ValidateAudience = !string.IsNullOrWhiteSpace(identityOptions.Audience),
                ValidAudience = identityOptions.Audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };
            jwtOptions.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
            {
                OnTokenValidated = context => ValidateSingleGuidSubjectClaim(
                    context,
                    "Invalid or missing subject ('sub') claim.")
            };
        });

builder.Services.AddOptions<Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions>(Construction.Platform.Infrastructure.Operators.OperatorJwtDefaults.Scheme)
    .Configure<Microsoft.Extensions.Options.IOptions<Construction.Platform.Infrastructure.Identity.IdentityOptions>, Microsoft.Extensions.Hosting.IHostEnvironment>(
        (jwtOptions, identityOptionsAccessor, env) =>
        {
            var identityOptions = identityOptionsAccessor.Value;
            jwtOptions.MapInboundClaims = false;
            jwtOptions.RequireHttpsMetadata = !env.IsDevelopment();
            jwtOptions.SaveToken = true;
            jwtOptions.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(identityOptions.JwtSigningKey)),
                ValidateIssuer = !string.IsNullOrWhiteSpace(identityOptions.Issuer),
                ValidIssuer = identityOptions.Issuer,
                ValidateAudience = true,
                ValidAudience = Construction.Platform.Infrastructure.Operators.OperatorJwtDefaults.Audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };
            jwtOptions.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
            {
                OnTokenValidated = context => ValidateSingleGuidSubjectClaim(
                    context,
                    "Invalid or missing operator subject ('sub') claim.")
            };
        });

// Use InMemory store only in Development
if (builder.Environment.IsDevelopment())
{
    builder.Services.RemoveAll<IProcessedEventStore>();
    builder.Services.AddSingleton<IProcessedEventStore, InMemoryProcessedEventStore>();

    // Same Development-only rule for the dead-letter admin store (PLT-204): the PostgreSQL store stays
    // the production default, while a local run can exercise list/replay/discard/409 without a database.
    builder.Services.RemoveAll<IDeadLetterStore>();
    builder.Services.RemoveAll<IOutboxMetricsStore>();
    builder.Services.AddSingleton<InMemoryDeadLetterStore>();
    builder.Services.AddSingleton<IDeadLetterStore>(sp => sp.GetRequiredService<InMemoryDeadLetterStore>());
    builder.Services.AddSingleton<IOutboxMetricsStore>(sp => sp.GetRequiredService<InMemoryDeadLetterStore>());

    // Same Development-only rule for the idempotency store (PLT-205).
    builder.Services.RemoveAll<Construction.Web.Idempotency.IIdempotencyStore>();
    builder.Services.AddSingleton<Construction.Web.Idempotency.IIdempotencyStore,
        Construction.Web.Idempotency.InMemoryIdempotencyStore>();

    // Development-only file/notification adapters: no provider credentials exist locally, and the
    // production defaults stay fail-closed.
    builder.Services.RemoveAll<Construction.Platform.Core.Application.Notifications.INotificationRecipientResolver>();
    builder.Services.AddSingleton<Construction.Platform.Core.Application.Notifications.INotificationRecipientResolver,
        Construction.Platform.Infrastructure.Notifications.FakeNotificationRecipientResolver>();
    builder.Services.RemoveAll<Construction.Platform.Core.Application.Files.IObjectStorage>();
    builder.Services.AddSingleton<Construction.Platform.Core.Application.Files.IObjectStorage,
        Construction.Platform.Infrastructure.Files.InMemoryObjectStorage>();
    builder.Services.RemoveAll<Construction.Platform.Core.Application.Files.IFileAccessChecker>();
    builder.Services.AddSingleton<Construction.Platform.Core.Application.Files.IFileAccessChecker,
        Construction.Platform.Infrastructure.Files.FakeFileAccessChecker>();
}

// CORS configuration for Web client
builder.Services.AddCors(options =>
{
    options.AddPolicy("WebClient", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? [
                "http://localhost:3000",
                "http://127.0.0.1:3000",
                "http://localhost:8081",
                "http://127.0.0.1:8081"
            ];
        policy.WithOrigins(origins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()
              .WithExposedHeaders("ETag", "X-Correlation-ID");
    });
});

// OpenAPI configuration
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Construction API";
        document.Info.Version = "v1";
        document.Info.Description = "Bonyan construction ERP, modular monolith.";
        return Task.CompletedTask;
    });

    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
    options.AddOperationTransformer<PermissionOperationTransformer>();
});

var app = builder.Build();

// BR-CTL-05 / Spec 20 §6: Fail fast on startup if any registered event consumer lacks a valid module_code.
Construction.Platform.Infrastructure.Entitlements.EventConsumerModuleCodeValidator.ValidateRegisteredConsumers(
    builder.Services,
    app.Services);

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseWebExceptionHandler();
app.UseCors("WebClient");

// PLT-233: trusted forwarded headers must run before authentication and rate limiting.
// Only explicitly configured proxies/networks are trusted; production fails closed without them.
app.UsePlatformTrustedForwardedHeaders();
app.UsePlatformAuthRateLimiting();

// Authentication must run before the rate limiter: the platform admin policies partition per user, and
// the partition key reads HttpContext.User, which is empty until authentication has populated it.
// Limiting before authorization also rejects an abusive caller before permission checks run.
app.UseAuthentication();
app.UseMiddleware<TenantLogScopeMiddleware>();
app.UseRateLimiter();
app.UseMiddleware<Construction.Platform.Infrastructure.Middleware.TenantSuspensionMiddleware>();
app.UseMiddleware<Construction.Platform.Infrastructure.Middleware.EntitlementGateMiddleware>();
app.UseAuthorization();

// PLT-205: idempotency runs after authorization so a replay is re-authorised, and after the rate
// limiter so duplicate floods are throttled before they touch the key store.
app.UseMiddleware<Construction.Web.Idempotency.IdempotencyMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    app.UseSwaggerUI(ui =>
    {
        ui.SwaggerEndpoint("/openapi/v1.json", "Construction API v1");
        ui.RoutePrefix = "swagger";
    });

    // PLT-201 Messaging test endpoint
    app.MapPost("/dev/messaging-test",
        async (
            MessagingTestRequest request,
            TestConsumer consumer,
            MessagingTestProbe probe,
            CancellationToken cancellationToken) =>
        {
            if (request.EventId == Guid.Empty)
            {
                return Results.BadRequest(new
                {
                    error = "EventId must not be empty."
                });
            }

            if (request.TenantId == Guid.Empty)
            {
                return Results.BadRequest(new
                {
                    error = "TenantId must not be empty."
                });
            }

            if (string.IsNullOrWhiteSpace(request.Message))
            {
                return Results.BadRequest(new
                {
                    error = "Message must not be empty."
                });
            }

            var envelope = new EventEnvelope<MessagingTestPayload>(
                EventId: request.EventId,
                Type: "plt201.test",
                OccurredAt: DateTimeOffset.UtcNow,
                TenantId: request.TenantId,
                ProjectId: null,
                ActorId: null,
                CorrelationId: request.EventId,
                CausationId: null,
                Payload: new MessagingTestPayload(request.Message));

            var countBefore = probe.GetCount(request.EventId);

            await consumer.HandleAsync(
                envelope,
                cancellationToken);

            var countAfter = probe.GetCount(request.EventId);

            var processedNow = countAfter > countBefore;

            return Results.Ok(new
            {
                eventId = request.EventId,
                tenantId = request.TenantId,
                processedNow,
                duplicate = !processedNow,
                message = processedNow
                    ? "Event processed successfully."
                    : "Duplicate event ignored."
            });
        })
        .WithTags("PLT-201 Messaging Test")
        .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
        .WithName("TestMessagingConsumer")
        .WithSummary("Test PLT-201 message idempotency");
}

// Health endpoint
app.MapGet("/health", () => Results.Ok(new { status = "ok" }))
   .WithTags("Health")
   .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
   .WithName("Health");

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }))
   .WithTags("Health")
   .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
   .WithName("HealthLive")
   .WithSummary("Process liveness probe");

app.MapGet("/health/ready", async (IDatabaseReadinessCheck readiness, CancellationToken cancellationToken) =>
       await readiness.IsReadyAsync(cancellationToken)
           ? Results.Ok(new { status = "ready" })
           : Results.Json(new { status = "not_ready" }, statusCode: StatusCodes.Status503ServiceUnavailable))
   .WithTags("Health")
   .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
   .WithName("HealthReady")
   .WithSummary("Readiness probe: PostgreSQL connectivity");

// Aggregated work queue for the current user (Phase 7).
app.MapGet("/api/v1/platform/my-work", async (
        HttpContext httpContext,
        IPendingApprovalQuery pendingApprovals,
        IExceptionService exceptions,
        INotificationReader notifications,
        IAuthorizationContext authorization,
        ITenantSetter tenantSetter,
        CancellationToken cancellationToken) =>
    {
        var tenantClaim = httpContext.User.FindFirst("tid");
        var actorClaim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier) ?? httpContext.User.FindFirst("sub");
        if (!Guid.TryParse(tenantClaim?.Value, out var tenantId) || tenantId == Guid.Empty
            || !Guid.TryParse(actorClaim?.Value, out var actorId) || actorId == Guid.Empty)
        {
            return Results.Forbid();
        }

        using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

        var canViewApprovals = await authorization.HasPermissionAsync(
            tenantId, actorId, "platform.approval.decide", cancellationToken);
        var canViewExceptions = await authorization.HasPermissionAsync(
            tenantId, actorId, "reporting.exception.view", cancellationToken);

        var visibleApprovals = Array.Empty<PendingApprovalDto>();
        if (canViewApprovals)
        {
            var approvalRows = await pendingApprovals.ListAsync(cancellationToken);
            visibleApprovals = approvalRows
                .Where(x => x.ApproverIds.Contains(actorId))
                .OrderBy(x => x.RequestedAt)
                .ToArray();
        }

        IReadOnlyList<Construction.Reporting.Contracts.Dtos.ExceptionDto> exceptionRows = Array.Empty<Construction.Reporting.Contracts.Dtos.ExceptionDto>();
        if (canViewExceptions)
        {
            var exceptionResult = await exceptions.ListAsync(
                new Construction.Reporting.Core.Application.ExceptionFilter(),
                includeCost: true,
                cancellationToken);
            exceptionRows = exceptionResult.IsSuccess
                ? exceptionResult.Value
                : Array.Empty<Construction.Reporting.Contracts.Dtos.ExceptionDto>();
        }

        var notificationRows = await notifications.InboxAsync(
            actorId, unreadOnly: false, includeArchived: false,
            cursorCreatedAt: null, cursorId: null, pageSize: 50,
            cancellationToken);

        return Results.Ok(new
        {
            approvals = visibleApprovals,
            exceptions = exceptionRows,
            notifications = notificationRows,
        });
    })
    .RequireAuthorization()
    .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
    .WithName("GetMyWork")
    .WithSummary("Aggregated work queue for the current user")
    .WithDescription("Requires authentication. Returns pending approvals, reporting exceptions, and notifications.");

// Map application modules
app.MapAppModules();

await app.RunAsync();

// PLT-201 test types
namespace Construction.Api
{
    // Test event payload
    public sealed record MessagingTestPayload(string Message);

    // Test endpoint request
    public sealed record MessagingTestRequest(
        Guid EventId,
        Guid TenantId,
        string Message);

    // Tracks handler executions during the current application process
    public sealed class MessagingTestProbe
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, int>
            _handledEvents = new();

        public void MarkHandled(Guid eventId)
        {
            _handledEvents.AddOrUpdate(
                eventId,
                1,
                (_, count) => count + 1);
        }

        public int GetCount(Guid eventId)
        {
            return _handledEvents.TryGetValue(
                eventId,
                out var count)
                ? count
                : 0;
        }
    }

    // Test consumer for PLT-201
    public sealed class TestConsumer
        : IdempotentConsumer<MessagingTestPayload>
    {
        private readonly MessagingTestProbe _probe;

        public TestConsumer(
            IProcessedEventStore eventStore,
            ITenantSetter tenantSetter,
            MessagingTestProbe probe)
            : base(eventStore, tenantSetter)
        {
            _probe = probe;
        }

        public override string ModuleCode => "platform";

        protected override Task HandleInTransactionAsync(
            EventEnvelope<MessagingTestPayload> envelope,
            IConsumerTransactionContext context,
            CancellationToken cancellationToken)
        {
            Console.WriteLine(
                $"PLT-201 handled event {envelope.EventId}: {envelope.Payload.Message}");

            _probe.MarkHandled(envelope.EventId);

            return Task.CompletedTask;
        }
    }
}
