using System.Security.Claims;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Imports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Api;

/// <summary>
/// PLT-210 endpoints (spec 01 §7.8). Every action is authorised twice: the caller must be authenticated,
/// and must hold the permission the import type itself declares (<c>&lt;module&gt;.&lt;resource&gt;.import</c>),
/// which Platform reads from the type registry instead of hard-coding a module.
/// </summary>
public static class ImportEndpoints
{
    private const long MaxBytes = 25L * 1024 * 1024;

    public static IEndpointRouteBuilder MapImportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // The entitlement gate fails closed for an authenticated route without module ownership
        // metadata, so the import surface must declare that it belongs to the Platform module.
        var group = endpoints.MapGroup("/api/v1/platform")
            .WithTags("Platform Imports")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        group.MapGet("/import-types", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var types = await imports.ListTypesAsync(
                    permission => authorization.HasPermissionAsync(
                        tenantId, actorId, permission, cancellationToken),
                    cancellationToken).ConfigureAwait(false);

                return Results.Ok(types);
            })
            .RequireAuthorization()
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListImportTypes")
            .WithSummary("Import types the caller may run")
            .WithDescription("Filtered by the permission each type declares (spec 01 §7.8).");

        group.MapPost("/imports", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!httpContext.Request.HasFormContentType)
                {
                    return PlatformApiResults.Code(
                        StatusCodes.Status415UnsupportedMediaType,
                        "platform.import_file_required",
                        "A multipart form with a file is required.");
                }

                var form = await httpContext.Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
                var file = form.Files.GetFile("file");
                if (file is null || file.Length == 0)
                {
                    return PlatformApiResults.Code(
                        StatusCodes.Status400BadRequest,
                        "platform.import_file_required",
                        "A file is required.");
                }

                if (file.Length > MaxBytes)
                {
                    return PlatformApiResults.Code(
                        StatusCodes.Status413PayloadTooLarge,
                        PlatformErrorCodes.FileTooLarge,
                        PlatformErrorCodes.English(PlatformErrorCodes.FileTooLarge));
                }

                var typeCode = form["typeCode"].ToString();
                if (string.IsNullOrWhiteSpace(typeCode))
                {
                    return PlatformApiResults.Code(
                        StatusCodes.Status400BadRequest,
                        "platform.import_type_unknown",
                        "A typeCode is required.");
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

                var type = (await imports.ListTypesAsync(
                        _ => Task.FromResult(true), cancellationToken).ConfigureAwait(false))
                    .FirstOrDefault(candidate => string.Equals(candidate.Code, typeCode, StringComparison.Ordinal));

                if (type is null)
                {
                    return PlatformApiResults.FromError(Error.NotFound(
                        PlatformErrorCodes.ImportTypeUnknown,
                        PlatformErrorCodes.English(PlatformErrorCodes.ImportTypeUnknown)));
                }

                if (!await authorization.HasPermissionAsync(
                        tenantId, actorId, type.Permission, cancellationToken).ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                Guid? projectId = Guid.TryParse(form["projectId"], out var parsedProject) ? parsedProject : null;
                var mode = form["mode"].ToString();
                var sourceLabel = form["sourceLabel"].ToString();
                var options = form["options"].ToString();

                await using var stream = file.OpenReadStream();
                var result = await imports.CreateAsync(
                    new CreateImportRequest(
                        typeCode,
                        projectId,
                        string.IsNullOrWhiteSpace(mode) ? null : mode,
                        string.IsNullOrWhiteSpace(sourceLabel) ? null : sourceLabel,
                        string.IsNullOrWhiteSpace(options) ? null : options),
                    stream,
                    file.FileName,
                    file.ContentType,
                    actorId,
                    cancellationToken).ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Accepted($"/api/v1/platform/imports/{result.Value.Id}", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization()
            .WithName("CreateImport")
            .WithSummary("Upload a file and queue the parse")
            .WithDescription(
                "Requires the import type's own permission. Parsing runs in platform_import_parse, so this answers 202.");

        group.MapGet("/imports/{id:guid}", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var batch = await imports.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (batch is null)
                {
                    return NotFound();
                }

                if (!await CanSeeAsync(imports, authorization, tenantId, actorId, batch, cancellationToken)
                        .ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                return Results.Ok(batch);
            })
            .RequireAuthorization()
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("GetImport")
            .WithSummary("Read one import batch");

        group.MapGet("/imports/{id:guid}/rows", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                Guid id,
                int? take,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var preview = await imports.GetPreviewAsync(id, take ?? 200, cancellationToken)
                    .ConfigureAwait(false);

                if (preview is null)
                {
                    return NotFound();
                }

                if (!await CanSeeAsync(
                        imports, authorization, tenantId, actorId, preview.Batch, cancellationToken)
                        .ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                return Results.Ok(new { items = preview.Rows, preview.HasMoreRows });
            })
            .RequireAuthorization()
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListImportRows")
            .WithSummary("Preview rows (first 200 by default)");

        group.MapGet("/imports/{id:guid}/errors", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var preview = await imports.GetPreviewAsync(id, 200, cancellationToken).ConfigureAwait(false);

                if (preview is null)
                {
                    return NotFound();
                }

                if (!await CanSeeAsync(
                        imports, authorization, tenantId, actorId, preview.Batch, cancellationToken)
                        .ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                return Results.Ok(preview.Errors);
            })
            .RequireAuthorization()
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListImportErrors")
            .WithSummary("Arabic and English row messages");

        group.MapPut("/imports/{id:guid}/mapping", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                Guid id,
                RemapImportRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var batch = await imports.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (batch is null)
                {
                    return NotFound();
                }

                if (!await CanSeeAsync(imports, authorization, tenantId, actorId, batch, cancellationToken)
                        .ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                var result = await imports.RemapAsync(id, request.Mapping, actorId, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization()
            .WithName("RemapImport")
            .WithSummary("Re-map columns and re-parse");

        group.MapPost("/imports/{id:guid}/commit", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var batch = await imports.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (batch is null)
                {
                    return NotFound();
                }

                if (!await CanSeeAsync(imports, authorization, tenantId, actorId, batch, cancellationToken)
                        .ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                var result = await imports.CommitAsync(id, actorId, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization()
            .WithName("CommitImport")
            .WithSummary("Commit the batch (resumable; one chunk per transaction in skip_errors mode)");

        group.MapPost("/imports/{id:guid}/cancel", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var batch = await imports.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (batch is null)
                {
                    return NotFound();
                }

                if (!await CanSeeAsync(imports, authorization, tenantId, actorId, batch, cancellationToken)
                        .ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                var result = await imports.CancelAsync(id, actorId, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization()
            .WithName("CancelImport")
            .WithSummary("Cancel an uploaded or preview-ready batch");

        group.MapPost("/imports/{id:guid}/verify", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                Guid id,
                bool? verified,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var batch = await imports.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (batch is null)
                {
                    return NotFound();
                }

                if (!await CanSeeAsync(imports, authorization, tenantId, actorId, batch, cancellationToken)
                        .ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                var result = await imports.VerifyAsync(id, verified ?? true, actorId, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization()
            .WithName("VerifyImport")
            .WithSummary("Mark the batch verified or rejected (BR-PLT-124)");

        group.MapGet("/imports/{id:guid}/error-file", async (
                HttpContext httpContext,
                [FromServices] IImportService imports,
                IAuthorizationContext authorization,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var batch = await imports.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (batch is null)
                {
                    return NotFound();
                }

                if (!await CanSeeAsync(imports, authorization, tenantId, actorId, batch, cancellationToken)
                        .ConfigureAwait(false))
                {
                    return Results.Forbid();
                }

                var file = await imports.BuildErrorFileAsync(id, cancellationToken).ConfigureAwait(false);
                if (file.IsFailure)
                {
                    return PlatformApiResults.FromError(file.Error);
                }

                return Results.File(
                    file.Value,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"{batch.Number}-errors.xlsx");
            })
            .RequireAuthorization()
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("DownloadImportErrorFile")
            .WithSummary("Errors as an xlsx whose risky cells are prefixed");

        return endpoints;
    }

    private static async Task<bool> CanSeeAsync(
        [FromServices] IImportService imports,
        IAuthorizationContext authorization,
        Guid tenantId,
        Guid actorId,
        ImportBatchDto batch,
        CancellationToken cancellationToken)
    {
        var type = (await imports.ListTypesAsync(_ => Task.FromResult(true), cancellationToken)
                .ConfigureAwait(false))
            .FirstOrDefault(candidate => string.Equals(candidate.Code, batch.ImportType, StringComparison.Ordinal));

        return type is not null
            && await authorization.HasPermissionAsync(tenantId, actorId, type.Permission, cancellationToken)
                .ConfigureAwait(false);
    }

    private static IResult NotFound() =>
        PlatformApiResults.FromError(Error.NotFound(
            PlatformErrorCodes.ImportNotFound,
            PlatformErrorCodes.English(PlatformErrorCodes.ImportNotFound)));

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid tenantId, out Guid actorId)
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
