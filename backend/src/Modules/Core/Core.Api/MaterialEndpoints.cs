using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Kernel;
using Construction.Modules;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class MaterialEndpoints
{
    public static IEndpointRouteBuilder MapMaterialEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapCategories(endpoints);
        MapMaterials(endpoints);
        return endpoints;
    }

    private static void MapCategories(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core/material-categories")
            .WithTags("Core Material Categories")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // GET /api/v1/core/material-categories?isActive=
        group.MapGet("", async (IMaterialService service, bool? isActive, CancellationToken ct) =>
            {
                var result = await service.ListCategoriesAsync(isActive, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialView)
            .WithName("ListMaterialCategories")
            .WithSummary("List material categories")
            .WithDescription("Returns material categories ordered by sort order, optionally filtered by active state. Requires core.material.view.");

        // POST /api/v1/core/material-categories
        group.MapPost("", async (
                HttpContext http, IMaterialService service, CreateMaterialCategoryRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.CreateCategoryAsync(actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(http, $"/api/v1/core/material-categories/{result.Value.Id}",
                        result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManageCatalog)
            .WithName("CreateMaterialCategory")
            .WithSummary("Create a material category")
            .WithDescription("Creates a category with its validity period (BR-COR-33) and volatility class. Requires core.material.manage_catalog.");

        // PATCH /api/v1/core/material-categories/{id}
        group.MapPatch("/{id:guid}", async (
                HttpContext http, IMaterialService service, IIfMatchAccessor ifMatch, Guid id,
                UpdateMaterialCategoryRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                    return ifMatchError!;

                var result = await service.UpdateCategoryAsync(id, actorId, request, expectedRowVersion, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManageCatalog)
            .WithIfMatchRequired()
            .WithName("UpdateMaterialCategory")
            .WithSummary("Update a material category")
            .WithDescription("Updates names, validity days, sort order and defaults. Requires core.material.manage_catalog and If-Match.");

        // POST /api/v1/core/material-categories/{id}/deactivate
        group.MapPost("/{id:guid}/deactivate", async (
                HttpContext http, IMaterialService service, IIfMatchAccessor ifMatch, Guid id, CancellationToken ct) =>
            {
                if (!CoreApiIfMatch.TryParseOptional(ifMatch, out var expectedRowVersion, out var ifMatchError))
                    return ifMatchError!;

                var result = await service.DeactivateCategoryAsync(id, expectedRowVersion, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManageCatalog)
            .WithName("DeactivateMaterialCategory")
            .WithSummary("Deactivate a material category")
            .WithDescription("Stops new materials from being created in the category. Requires core.material.manage_catalog.");

        // POST /api/v1/core/material-categories/{id}/reactivate
        group.MapPost("/{id:guid}/reactivate", async (
                HttpContext http, IMaterialService service, IIfMatchAccessor ifMatch, Guid id, CancellationToken ct) =>
            {
                if (!CoreApiIfMatch.TryParseOptional(ifMatch, out var expectedRowVersion, out var ifMatchError))
                    return ifMatchError!;

                var result = await service.ReactivateCategoryAsync(id, expectedRowVersion, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManageCatalog)
            .WithName("ReactivateMaterialCategory")
            .WithSummary("Reactivate a material category")
            .WithDescription("Brings a deactivated category back into use. Requires core.material.manage_catalog.");

        // GET /api/v1/core/material-categories/{id}/attributes
        group.MapGet("/{id:guid}/attributes", async (IMaterialService service, Guid id, CancellationToken ct) =>
            {
                var result = await service.ListAttributesAsync(id, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialView)
            .WithName("ListMaterialCategoryAttributes")
            .WithSummary("List a category's specs schema")
            .WithDescription("Returns the attributes a material of this category must describe in its specs. Requires core.material.view.");

        // POST /api/v1/core/material-categories/{id}/attributes
        group.MapPost("/{id:guid}/attributes", async (
                HttpContext http, IMaterialService service, Guid id,
                CreateCategoryAttributeRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.AddAttributeAsync(id, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/core/material-categories/{id}/attributes/{result.Value.Id}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManageCatalog)
            .WithName("AddMaterialCategoryAttribute")
            .WithSummary("Add a specs attribute to a category")
            .WithDescription("Adds a snake_case attribute (text, number, enum or bool). Requires core.material.manage_catalog.");

        // PATCH /api/v1/core/material-categories/{id}/attributes/{attrId}
        group.MapPatch("/{id:guid}/attributes/{attrId:guid}", async (
                HttpContext http, IMaterialService service, Guid id, Guid attrId,
                UpdateCategoryAttributeRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.UpdateAttributeAsync(id, attrId, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManageCatalog)
            .WithName("UpdateMaterialCategoryAttribute")
            .WithSummary("Update a specs attribute")
            .WithDescription("Updates names, flags, unit and enum values; the key and data type are fixed. Requires core.material.manage_catalog.");
    }

    private static void MapMaterials(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core/materials")
            .WithTags("Core Materials")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // POST /api/v1/core/materials:import - upload through the Platform import pipeline (Spec 02 §7.5)
        endpoints.MapPost("/api/v1/core/materials:import", async (
                HttpContext http, IMaterialImportStarter starter, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                if (!http.Request.HasFormContentType)
                {
                    return FromError(Construction.Kernel.Error.Validation(
                        "core.material_import_file_required", "A multipart form with a file is required."));
                }

                var form = await http.Request.ReadFormAsync(ct).ConfigureAwait(false);
                var file = form.Files.GetFile("file");
                if (file is null || file.Length == 0)
                {
                    return FromError(Construction.Kernel.Error.Validation(
                        "core.material_import_file_required", "A file is required."));
                }

                await using var stream = file.OpenReadStream();
                var result = await starter
                    .StartAsync(stream, file.FileName, file.ContentType, actorId, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Accepted($"/api/v1/platform/imports/{result.Value.ImportId}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialImport)
            .WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .WithName("ImportMaterials")
            .WithSummary("Import materials from a file")
            .WithDescription("Creates an import batch of type core.materials. The Platform pipeline parses it and returns a preview before commit. Requires core.material.import.");

        // GET /api/v1/core/materials?categoryId=&status=&q=
        group.MapGet("", async (
                IMaterialService service, Guid? categoryId, string? status, string? q, CancellationToken ct) =>
            {
                var result = await service.ListAsync(categoryId, status, q, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialView)
            .WithName("ListMaterials")
            .WithSummary("List materials")
            .WithDescription("Returns materials filtered by category, status and free text. Requires core.material.view.");

        // GET /api/v1/core/materials/{id}
        group.MapGet("/{id:guid}", async (HttpContext http, IMaterialService service, Guid id, CancellationToken ct) =>
            {
                var result = await service.GetAsync(id, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialView)
            .WithName("GetMaterial")
            .WithSummary("Get a material")
            .WithDescription("Returns a material with its specs and aliases. Requires core.material.view.");

        // POST /api/v1/core/materials
        group.MapPost("", async (
                HttpContext http, IMaterialService service, IAuthorizationService authorization,
                CreateMaterialRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var canApprove = (await authorization
                    .AuthorizeAsync(http.User, CorePermissions.MaterialApprove).ConfigureAwait(false)).Succeeded;
                var result = await service.CreateAsync(actorId, request, canApprove, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(http, $"/api/v1/core/materials/{result.Value.Id}",
                        result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialCreate)
            .WithName("CreateMaterial")
            .WithSummary("Create a material")
            .WithDescription("Creates a material with a MAT code; required category specs are validated (BR-COR-34). Requires core.material.create.");

        group.MapPatch("/{id:guid}", async (
                HttpContext http, IMaterialService service, IIfMatchAccessor ifMatch, Guid id,
                UpdateMaterialRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expected, out var invalid))
                    return invalid!;

                var result = await service.UpdateAsync(id, actorId, request, expected, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManage)
            .WithIfMatchRequired()
            .WithName("UpdateMaterial")
            .WithSummary("Edit a material")
            .WithDescription("Replaces the editable fields; category and base unit are fixed. Requires core.material.manage and If-Match.");

        group.MapPost("/{id:guid}/merge", async (
                HttpContext http, IMaterialService service, Guid id, MergeMaterialRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.MergeAsync(id, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialMerge)
            .WithName("MergeMaterial")
            .WithSummary("Merge a duplicate material")
            .WithDescription("Merges the material into the target and returns the target (BR-COR-36). Requires core.material.merge.");

        group.MapPost("/merges/{mergeLogId:guid}/undo", async (
                HttpContext http, IMaterialService service, Guid mergeLogId, UndoMaterialMergeRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.UndoMergeAsync(mergeLogId, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialMerge)
            .WithName("UndoMaterialMerge")
            .WithSummary("Undo a material merge")
            .WithDescription("Restores the merged material within 90 days (BR-COR-36). Requires core.material.merge.");

        group.MapPost("/match", async (
                IMaterialService service, MatchMaterialRequest request, CancellationToken ct) =>
            {
                var result = await service.MatchAsync(request, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialView)
            .WithName("MatchMaterial")
            .WithSummary("Match free text to materials")
            .WithDescription("Returns up to five scored candidates (BR-COR-37). Requires core.material.view.");

        group.MapPost("/{id:guid}/alternatives", async (
                HttpContext http, IMaterialService service, Guid id, AddAlternativeRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.AddAlternativeAsync(id, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/core/materials/{id}/alternatives/{result.Value.Id}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManage)
            .WithName("AddMaterialAlternative")
            .WithSummary("Add a substitute material")
            .WithDescription("Links two materials as alternatives of each other. Requires core.material.manage.");

        group.MapDelete("/{id:guid}/alternatives/{alternativeId:guid}", async (
                IMaterialService service, Guid id, Guid alternativeId, CancellationToken ct) =>
            {
                var result = await service.DeleteAlternativeAsync(id, alternativeId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManage)
            .WithName("DeleteMaterialAlternative")
            .WithSummary("Remove a substitute material")
            .WithDescription("Removes an alternative link. Requires core.material.manage.");

        MapTransition(group, "approve", "ApproveMaterial", "Approve a material",
            "Moves a pending_review material to active. Requires core.material.approve.",
            CorePermissions.MaterialApprove, (s, id, ct) => s.ApproveAsync(id, ct));
        MapTransition(group, "deactivate", "DeactivateMaterial", "Deactivate a material",
            "Moves an active material to inactive. Requires core.material.manage.",
            CorePermissions.MaterialManage, (s, id, ct) => s.DeactivateAsync(id, ct));
        MapTransition(group, "reactivate", "ReactivateMaterial", "Reactivate a material",
            "Moves an inactive material back to active. Requires core.material.manage.",
            CorePermissions.MaterialManage, (s, id, ct) => s.ReactivateAsync(id, ct));

        // POST /api/v1/core/materials/{id}/aliases
        group.MapPost("/{id:guid}/aliases", async (
                HttpContext http, IMaterialService service, Guid id, AddAliasRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.AddAliasAsync(id, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/core/materials/{id}/aliases/{result.Value.Id}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManage)
            .WithName("AddMaterialAlias")
            .WithSummary("Add a material alias")
            .WithDescription("Adds an alternative name; a normalised alias must be unique per supplier scope (BR-COR-35). Requires core.material.manage.");

        // DELETE /api/v1/core/materials/{id}/aliases/{aliasId}
        group.MapDelete("/{id:guid}/aliases/{aliasId:guid}", async (
                IMaterialService service, Guid id, Guid aliasId, CancellationToken ct) =>
            {
                var result = await service.DeleteAliasAsync(id, aliasId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.MaterialManage)
            .WithName("DeleteMaterialAlias")
            .WithSummary("Remove a material alias")
            .WithDescription("Deletes an alias from a material. Requires core.material.manage.");
    }

    private static void MapTransition(
        RouteGroupBuilder group, string action, string name, string summary, string description, string permission,
        Func<IMaterialService, Guid, CancellationToken, Task<Result<MaterialDetail>>> run)
    {
        group.MapPost($"/{{id:guid}}/{action}", async (
                HttpContext http, IMaterialService service, Guid id, CancellationToken ct) =>
            {
                var result = await run(service, id, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(permission)
            .WithName(name)
            .WithSummary(summary)
            .WithDescription(description);
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
