using Construction.Web.ETag;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Construction.Core.Api;

internal static class CoreApiIfMatch
{
    public static bool TryValidate(
        IIfMatchAccessor ifMatch,
        out uint? expectedRowVersion,
        out IResult? errorResult)
    {
        var condition = ifMatch.Condition;
        if (condition.IsMissing)
        {
            expectedRowVersion = null;
            errorResult = Problem(
                StatusCodes.Status428PreconditionRequired,
                "platform.precondition_required",
                "The If-Match header is required for this operation.");
            return false;
        }

        if (condition.IsMalformed)
        {
            expectedRowVersion = null;
            errorResult = Problem(
                StatusCodes.Status400BadRequest,
                "platform.precondition_failed",
                condition.MalformedReason ?? "Malformed If-Match header value.");
            return false;
        }

        if (condition.IsWildcard)
        {
            expectedRowVersion = null;
            errorResult = null;
            return true;
        }

        foreach (var tag in condition.EntityTags)
        {
            if (ETagHelper.TryParseETag(tag, out var version))
            {
                expectedRowVersion = version;
                errorResult = null;
                return true;
            }
        }

        expectedRowVersion = null;
        errorResult = Problem(
            StatusCodes.Status412PreconditionFailed,
            "concurrency.precondition_failed",
            "The If-Match header must contain a strong ETag with the row version or '*'.");
        return false;
    }

    public static bool TryParseOptional(
        IIfMatchAccessor ifMatch,
        out uint? expectedRowVersion,
        out IResult? errorResult)
    {
        if (ifMatch.Condition.IsMissing)
        {
            expectedRowVersion = null;
            errorResult = null;
            return true;
        }

        return TryValidate(ifMatch, out expectedRowVersion, out errorResult);
    }

    public static IResult OkWithETag<T>(HttpContext httpContext, T value, uint rowVersion)
    {
        httpContext.Response.Headers.ETag = ETagHelper.ToETag(rowVersion);
        return Results.Ok(value);
    }

    public static IResult CreatedWithETag<T>(HttpContext httpContext, string uri, T value, uint rowVersion)
    {
        httpContext.Response.Headers.ETag = ETagHelper.ToETag(rowVersion);
        return Results.Created(uri, value);
    }

    private static IResult Problem(int statusCode, string code, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title  = code,
            Title = code,
            Detail = detail
        };
        problem.Extensions["code"] = code;
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
