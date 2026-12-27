using System.Security.Claims;
using System.Threading.RateLimiting;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Api.RateLimiting;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Outbox;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Api;

public static class PlatformApiRegistration
{
    private const string AdminMutationRateLimit = "platform-outbox-admin";
    private const int MaxNoteLength = 500;
    private const int MaxEventTypeLength = 200;

    // Spec 01 §7.5 (outbox admin table) and §10.2 (permission catalogue): listing/inspecting dead
    // letters and the lag metric use `platform.outbox.view`; replay and discard use
    // `platform.outbox.manage`. The recipe's `platform.outbox.replay` does not exist in the catalogue.
    private const string ViewPermission = "platform.outbox.view";
    private const string ManagePermission = "platform.outbox.manage";

    private static readonly string[] KnownResolutions = ["open", "replayed", "discarded"];

    public static IServiceCollection AddPlatformApi(this IServiceCollection services, IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);

        // PLT-233: hosting-independent auth rate limiting and trusted forwarded-header contracts.
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<PlatformAuthRateLimitingOptions>()
            .Bind(config.GetSection(PlatformAuthRateLimitingOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PlatformAuthRateLimitingOptions>,
            PlatformAuthRateLimitingOptionsValidator>();
        services.AddSingleton(sp => TrustedProxyConfiguration.Parse(
            sp.GetRequiredService<IOptions<PlatformAuthRateLimitingOptions>>().Value));
        services.AddSingleton<IClientIpResolver, ClientIpResolver>();
        services.AddSingleton<PlatformAuthPartitionKeyer>();
        services.AddSingleton<PlatformAuthRateLimitRegistry>();

        // PLT-107: Dynamic database-backed authorization via PlatformAuthorizationPolicyProvider replaces
        // the legacy stub .RequireClaim("permission", ...) policy registrations.
        services.AddAuthorization();

        // Replay and discard are the only state-changing admin operations here, so they are throttled
        // per user (E-series abuse case) rather than globally.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(AdminMutationRateLimit, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                        ?? context.User.FindFirstValue("sub")
                        ?? "anonymous",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));

            options.AddPolicy("operator-auth", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 20,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));

            options.AddPolicy("platform-auth-public", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 20,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });

        return services;
    }

    public static IEndpointRouteBuilder MapPlatformEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/outbox/dead")
            .WithTags("Platform Outbox Dead Letters")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        group.MapGet("", async (
                HttpContext httpContext,
                IDeadLetterStore store,
                ITenantSetter tenantSetter,
                string? eventType,
                string? resolution,
                DateTimeOffset? cursorDeadAt,
                Guid? cursorId,
                int? pageSize,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                var size = pageSize ?? 50;
                if (size is < 1 or > 100 || cursorDeadAt.HasValue != cursorId.HasValue)
                {
                    return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                        PlatformErrorCodes.InvalidPagination, "pageSize must be between 1 and 100, and both cursors supplied together."));
                }

                var typeFilter = string.IsNullOrWhiteSpace(eventType) ? null : eventType.Trim();
                if (typeFilter is { Length: > MaxEventTypeLength })
                {
                    return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                        PlatformErrorCodes.InvalidFilter, "eventType is too long."));
                }

                var resolutionFilter = string.IsNullOrWhiteSpace(resolution) ? null : resolution.Trim();
                if (resolutionFilter is not null && !KnownResolutions.Contains(resolutionFilter))
                {
                    return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                        PlatformErrorCodes.InvalidFilter, "resolution must be open, replayed or discarded."));
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var rows = await store.ListAsync(
                    tenantId,
                    typeFilter,
                    resolutionFilter,
                    cursorDeadAt,
                    cursorId,
                    size,
                    cancellationToken);

                var hasMore = rows.Count > size;
                var items = rows.Take(size).ToArray();
                return Results.Ok(new
                {
                    items,
                    hasMore,
                    nextCursorDeadAt = hasMore && items.Length > 0 ? items[^1].DeadAt : (DateTimeOffset?)null,
                    nextCursorId = hasMore && items.Length > 0 ? items[^1].Id : (Guid?)null
                });
            })
            .RequireAuthorization(ViewPermission)
            .WithName("ListDeadOutboxMessages")
            .WithSummary("List dead-lettered outbox events")
            .WithDescription(
                "Tenant-scoped keyset pagination; filters eventType and resolution. Requires platform.outbox.view.");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IDeadLetterStore store,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var row = await store.GetAsync(tenantId, id, cancellationToken);
                return row is null
                    ? PlatformApiResults.FromError(Construction.Kernel.Error.NotFound(
                        PlatformErrorCodes.DeadMessageNotFound,
                        PlatformErrorCodes.English(PlatformErrorCodes.DeadMessageNotFound)))
                    : Results.Ok(row);
            })
            .RequireAuthorization(ViewPermission)
            .WithName("GetDeadOutboxMessage")
            .WithSummary("Get a dead-lettered outbox event")
            .WithDescription("Requires platform.outbox.view.");

        group.MapPost("/{id:guid}/replay", async (
                HttpContext httpContext,
                IDeadLetterStore store,
                ITenantSetter tenantSetter,
                Guid id,
                ReplayDeadOutboxRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }
                if (!IsValidNote(request.Reason))
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["reason"] = [$"A replay reason of 1 to {MaxNoteLength} characters is required."]
                    });
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

                // R-204-05: replaying a financial event needs the platform operator claim as well as
                // the tenant-admin manage permission. Non-financial events keep the tenant grant.
                var dead = await store.GetAsync(tenantId, id, cancellationToken);
                if (dead is not null && IsFinancialEvent(dead.Type) && !IsPlatformOperator(httpContext.User))
                {
                    return PlatformApiResults.FromError(Construction.Kernel.Error.Forbidden(
                        PlatformErrorCodes.FinancialEventRequiresOperator,
                        PlatformErrorCodes.English(PlatformErrorCodes.FinancialEventRequiresOperator)));
                }

                var result = await store.ReplayAsync(tenantId, actorId, id, request.Reason, cancellationToken);
                return result.State == DeadLetterResolutionState.Resolved
                    ? Results.Ok(new ReplayDeadOutboxResponse(id, result.EventId, result.At, actorId))
                    : MutationFailure(result);
            })
            .RequireAuthorization(ManagePermission)
            .RequireRateLimiting(AdminMutationRateLimit)
            .WithName("ReplayDeadOutboxMessage")
            .WithSummary("Replay a dead-lettered outbox event")
            .WithDescription(
                "Creates a fresh outbox event and records who replayed it and why. A second replay is 409. Requires platform.outbox.manage.");

        group.MapPost("/replay-batch", async (
                HttpContext httpContext,
                IDeadLetterStore store,
                ITenantSetter tenantSetter,
                ReplayBatchDeadOutboxRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }
                if (!IsValidNote(request.Reason))
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["reason"] = [$"A replay reason of 1 to {MaxNoteLength} characters is required."]
                    });
                }
                var distinctIds = request.Ids?.Where(id => id != Guid.Empty).Distinct().ToArray() ?? [];
                if (distinctIds.Length == 0 || distinctIds.Length > 100)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["ids"] = ["Between 1 and 100 non-empty dead letter ids are required."]
                    });
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

                if (!IsPlatformOperator(httpContext.User))
                {
                    foreach (var id in distinctIds)
                    {
                        var dead = await store.GetAsync(tenantId, id, cancellationToken);
                        if (dead is not null && IsFinancialEvent(dead.Type))
                        {
                            return PlatformApiResults.FromError(Construction.Kernel.Error.Forbidden(
                                PlatformErrorCodes.FinancialEventRequiresOperator,
                                PlatformErrorCodes.English(PlatformErrorCodes.FinancialEventRequiresOperator)));
                        }
                    }
                }

                var result = await store.ReplayBatchAsync(tenantId, actorId, distinctIds, request.Reason, cancellationToken);
                return Results.Ok(new ReplayBatchDeadOutboxResponse(
                    result.ReplayedCount,
                    result.ReplayedEventIds,
                    result.SkippedIds,
                    result.At,
                    actorId));
            })
            .RequireAuthorization(ManagePermission)
            .RequireRateLimiting(AdminMutationRateLimit)
            .WithName("ReplayBatchDeadOutboxMessages")
            .WithSummary("Replay a batch of dead-lettered outbox events")
            .WithDescription(
                "Atomically replays open dead letters in one transaction; already-resolved or missing ids are skipped idempotently. Requires platform.outbox.manage.");

        group.MapPost("/{id:guid}/discard", async (
                HttpContext httpContext,
                IDeadLetterStore store,
                ITenantSetter tenantSetter,
                Guid id,
                DiscardDeadOutboxRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                // Spec 01 §4.5 / BR-PLT-63: a discard always needs a note.
                if (!IsValidNote(request.Note))
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["note"] = [$"A discard note of 1 to {MaxNoteLength} characters is required."]
                    });
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

                var dead = await store.GetAsync(tenantId, id, cancellationToken);
                if (dead is not null && IsFinancialEvent(dead.Type) && !IsPlatformOperator(httpContext.User))
                {
                    return PlatformApiResults.FromError(Construction.Kernel.Error.Forbidden(
                        PlatformErrorCodes.FinancialEventRequiresOperator,
                        PlatformErrorCodes.English(PlatformErrorCodes.FinancialEventRequiresOperator)));
                }

                var result = await store.DiscardAsync(tenantId, actorId, id, request.Note, cancellationToken);
                return result.State == DeadLetterResolutionState.Resolved
                    ? Results.Ok(new DiscardDeadOutboxResponse(id, result.At, actorId, request.Note.Trim()))
                    : MutationFailure(result);
            })
            .RequireAuthorization(ManagePermission)
            .RequireRateLimiting(AdminMutationRateLimit)
            .WithName("DiscardDeadOutboxMessage")
            .WithSummary("Discard a dead-lettered outbox event")
            .WithDescription("Resolves the dead letter without redelivery. The note is mandatory. Requires platform.outbox.manage.");

        endpoints.MapNotificationEndpoints();
        endpoints.MapApprovalEndpoints();
        endpoints.MapFileEndpoints();
        endpoints.MapNumberSeriesEndpoints();
        endpoints.MapImportEndpoints();
        endpoints.MapTaskEndpoints();

        endpoints.MapGet("/api/v1/platform/outbox/lag", async (
                HttpContext httpContext,
                IOutboxMetricsStore store,
                ITenantSetter tenantSetter,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                return Results.Ok(await store.GetLagAsync(tenantId, cancellationToken));
            })
            .WithTags("Platform Outbox Dead Letters")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
            .RequireAuthorization(ViewPermission)
            .WithName("GetOutboxLag")
            .WithSummary("Outbox lag for the current tenant")
            .WithDescription("Returns lagSeconds and pendingCount. Requires platform.outbox.view.");

        // Spec 01 §7.2, §7.3 & §7.5; Spec 17 §4.4: Platform authentication, session, RBAC, project membership, audit, and entitlements endpoints
        // Spec 01 §7.2, §7.3 & §7.5: Platform authentication, session, RBAC, project membership, and audit endpoints
        Endpoints.AuthEndpoints.MapAuthEndpoints(endpoints);
        Endpoints.UserEndpoints.MapUserEndpoints(endpoints);
        Endpoints.RbacEndpoints.MapRbacEndpoints(endpoints);
        Endpoints.ProjectMemberEndpoints.MapProjectMemberEndpoints(endpoints);
        Endpoints.AuditEndpoints.MapAuditEndpoints(endpoints);
        Endpoints.EntitlementEndpoints.MapEntitlementEndpoints(endpoints);
        Endpoints.OperatorEndpoints.MapOperatorEndpoints(endpoints);

        return endpoints;
    }

    /// <summary>404 for an unknown id, 409 when the row is no longer <c>open</c> (second replay).</summary>
    private static IResult MutationFailure(DeadLetterMutationResult result) =>
        result.State == DeadLetterResolutionState.NotFound
            ? PlatformApiResults.FromError(Construction.Kernel.Error.NotFound(
                PlatformErrorCodes.DeadMessageNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.DeadMessageNotFound)))
            : PlatformApiResults.FromError(Construction.Kernel.Error.Conflict(
                PlatformErrorCodes.DeadLetterResolved,
                PlatformErrorCodes.English(PlatformErrorCodes.DeadLetterResolved)));

    private static readonly string[] FinancialEventPrefixes =
        ["cost.", "cash.", "procurement.payment", "contracts."];

    private static bool IsFinancialEvent(string eventType) =>
        FinancialEventPrefixes.Any(prefix =>
            eventType.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static bool IsPlatformOperator(ClaimsPrincipal principal) =>
        principal.HasClaim("permission", "platform.outbox.operator")
        || principal.HasClaim(ClaimTypes.Role, "platform_operator");

    private static bool IsValidNote(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= MaxNoteLength;

    private static bool TryGetTenantAndActor(ClaimsPrincipal principal, out Guid tenantId, out Guid actorId)
    {
        tenantId = Guid.Empty;
        actorId = Guid.Empty;
        var tenantClaim = principal.FindFirstValue("tid");
        var actorClaim = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(tenantClaim, out tenantId)
            && tenantId != Guid.Empty
            && Guid.TryParse(actorClaim, out actorId)
            && actorId != Guid.Empty;
    }
}
