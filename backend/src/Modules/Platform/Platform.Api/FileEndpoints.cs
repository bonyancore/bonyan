using System.Security.Claims;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Api;

/// <summary>PLT-207 file upload/download endpoints (spec 01 §7.7).</summary>
public static class FileEndpoints
{
    public const string UploadPermission = "platform.file.upload";
    public const string ViewPermission = "platform.file.view";
    public const string ManagePermission = "platform.file.manage";
    public const string LinkPermission = "platform.file.link";

    public static IServiceCollection AddFilePolicies(this IServiceCollection services)
    {
        // PLT-107: All platform.* authorization policies resolve dynamically through
        // PlatformAuthorizationPolicyProvider (DB-backed PermissionRequirement for supported codes/aliases,
        // fail-closed Deny Policy for unsupported codes).
        services.AddAuthorization();

        return services;
    }

    public static IEndpointRouteBuilder MapFileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/files")
            .WithTags("Platform Files")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        group.MapPost("/uploads", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                CreateUploadRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await files.CreateUploadAsync(request, actorId, cancellationToken);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/platform/files/{result.Value.FileId}", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(UploadPermission)
            .WithName("CreateFileUpload")
            .WithSummary("Create an upload session and a short-lived pre-signed PUT URL")
            .WithDescription("Requires platform.file.upload. The storage key is server-generated.");

        // Development storage returns a memory:// URL that the browser cannot PUT to. This route
        // accepts the same bytes through the authenticated API. It is hidden from OpenAPI because
        // production clients must use the pre-signed storage URL.
        group.MapPut("/uploads/{id:guid}/content", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (httpContext.Request.ContentLength is not > 0)
                {
                    return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                        PlatformErrorCodes.FileSizeMismatch, "Content-Length must be positive."));
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await files.UploadContentAsync(
                    id,
                    actorId,
                    httpContext.Request.Body,
                    httpContext.Request.ContentLength.Value,
                    cancellationToken);
                return result.IsSuccess ? Results.NoContent() : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(UploadPermission)
            .ExcludeFromDescription()
            .WithName("UploadFileContent")
            .WithSummary("Upload file content through the API for development storage");

        group.MapPost("/{id:guid}/complete", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await files.CompleteUploadAsync(id, actorId, cancellationToken);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(UploadPermission)
            .WithName("CompleteFileUpload")
            .WithSummary("Verify the object and move the file to scanning")
            .WithDescription("Requires platform.file.upload. Completion enqueues the scan; download stays blocked.");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var file = await files.GetAsync(id, cancellationToken);
                return file is null
                    ? PlatformApiResults.FromError(Construction.Kernel.Error.NotFound(
                        PlatformErrorCodes.FileNotFound,
                        PlatformErrorCodes.English(PlatformErrorCodes.FileNotFound)))
                    : Results.Ok(file);
            })
            .RequireAuthorization(ViewPermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("GetFileMetadata")
            .WithSummary("Read safe file metadata")
            .WithDescription("Never returns storage keys or scanner internals. Requires platform.file.view.");

        group.MapPost("/{id:guid}/download", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var ip = httpContext.Connection.RemoteIpAddress?.ToString();
                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await files.DownloadAsync(id, actorId, ip, cancellationToken);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(ViewPermission)
            .WithName("DownloadFile")
            .WithSummary("Issue a five-minute pre-signed download URL")
            .WithDescription(
                "Re-checks linked-record access on every request and writes an audit row. Requires platform.file.view.");

        group.MapDelete("/{id:guid}", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var ip = httpContext.Connection.RemoteIpAddress?.ToString();
                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await files.DeleteAsync(id, actorId, ip, cancellationToken);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(ManagePermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("DeleteFile")
            .WithSummary("Logically delete a file")
            .WithDescription("Legal hold and posted financial links block deletion. Requires platform.file.manage.");

        group.MapPost("/{id:guid}/links", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                Guid id,
                CreateFileLinkRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (string.IsNullOrWhiteSpace(request.EntityType) || request.EntityId == Guid.Empty)
                {
                    return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                        PlatformErrorCodes.InvalidFilter, "entityType and entityId are required."));
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await files.AddLinkAsync(id, request, actorId, cancellationToken);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/platform/files/{id}/links", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(LinkPermission)
            .WithName("LinkFile")
            .WithSummary("Attach an available file to a business record")
            .WithDescription("Requires platform.file.link. Quarantined files cannot be linked.");

        group.MapGet("/{id:guid}/links", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                return Results.Ok(new { items = await files.ListLinksAsync(id, cancellationToken) });
            })
            .RequireAuthorization(ViewPermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListFileLinks")
            .WithSummary("List file links")
            .WithDescription("Requires platform.file.view.");

        group.MapGet("/by-entity", async (
                HttpContext httpContext,
                IFileService files,
                ITenantSetter tenantSetter,
                string entityType,
                Guid entityId,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                if (string.IsNullOrWhiteSpace(entityType) || entityId == Guid.Empty)
                {
                    return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                        PlatformErrorCodes.InvalidFilter, "entityType and entityId are required."));
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                return Results.Ok(await files.ListByEntityAsync(entityType, entityId, cancellationToken));
            })
            .RequireAuthorization(ViewPermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListFilesByEntity")
            .Produces<IReadOnlyList<FileMetadataDto>>()
            .WithSummary("List files linked to a business record")
            .WithDescription("Requires platform.file.view.");

        return endpoints;
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid tenantId, out Guid actorId)
    {
        tenantId = Guid.Empty;
        actorId = Guid.Empty;
        var tenant = principal.FindFirst("tid");
        var actor = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(tenant?.Value, out tenantId) && tenantId != Guid.Empty
            && Guid.TryParse(actor?.Value, out actorId) && actorId != Guid.Empty;
    }
}
