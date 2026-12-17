using System.Security.Claims;
using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Construction.Contracts.Api;

internal static class ContractsApiIfMatch
{
    public static IResult OkWithETag<T>(HttpContext httpContext, T value, uint rowVersion)
    {
        httpContext.Response.Headers.ETag = ETagHelper.ToETag(rowVersion);
        return Results.Ok(value);
    }

    public static IResult CreatedWithETag<T>(HttpContext httpContext, string location, T value, uint rowVersion)
    {
        httpContext.Response.Headers.ETag = ETagHelper.ToETag(rowVersion);
        return Results.Created(location, value);
    }

    public static IResult? ValidateIfMatch(HttpContext httpContext, uint currentRowVersion)
    {
        if (!httpContext.Request.Headers.TryGetValue("If-Match", out var headerValues))
        {
            return FromError(Error.PreconditionRequired(
                "contracts.if_match_required",
                "If-Match header is required for this mutation."));
        }

        var condition = ETagHelper.ParseIfMatch(headerValues);
        if (condition.IsMissing || condition.IsMalformed)
        {
            return FromError(Error.BadRequest(
                "contracts.if_match_invalid",
                condition.MalformedReason ?? "If-Match header is malformed."));
        }

        var currentTag = ETagHelper.ToETag(currentRowVersion);
        if (!condition.Matches(currentTag))
        {
            return FromError(Error.PreconditionFailed(
                "contracts.etag_mismatch",
                "The resource has been modified by another request."));
        }

        return null;
    }

    public static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Problem(problem);
    }

    public static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }

    public static async Task<bool> CanViewAmountsAsync(
        HttpContext httpContext,
        IAuthorizationService authorizationService)
    {
        try
        {
            var result = await authorizationService
                .AuthorizeAsync(httpContext.User, ContractsPermissions.AmountsView)
                .ConfigureAwait(false);
            return result.Succeeded;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }
}
