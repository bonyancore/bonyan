using Construction.Web.ETag;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Construction.Cost.Api;

/// <summary>
/// If-Match handling for the Cost endpoints, with the same contract Core uses: 428 when a mutation
/// requires the header, 400 when it is malformed, 412 when it carries no usable strong ETag.
/// </summary>
internal static class CostApiIfMatch
{
    public static bool TryRead(
        IIfMatchAccessor ifMatch,
        bool required,
        out uint? expectedRowVersion,
        out IResult? errorResult)
    {
        var condition = ifMatch.Condition;

        if (condition.IsMissing)
        {
            expectedRowVersion = null;
            errorResult = required
                ? Problem(
                    StatusCodes.Status428PreconditionRequired,
                    "platform.precondition_required",
                    "The If-Match header is required for this operation.")
                : null;
            return !required;
        }

        return TryValidate(condition, out expectedRowVersion, out errorResult);
    }

    public static bool TryValidate(
        IIfMatchAccessor ifMatch,
        out uint? expectedRowVersion,
        out IResult? errorResult) =>
        TryValidate(ifMatch.Condition, out expectedRowVersion, out errorResult);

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

    private static bool TryValidate(
        IfMatchCondition condition,
        out uint? expectedRowVersion,
        out IResult? errorResult)
    {
        expectedRowVersion = null;
        errorResult = null;

        if (condition.IsMalformed)
        {
            errorResult = Problem(
                StatusCodes.Status400BadRequest,
                "platform.precondition_failed",
                condition.MalformedReason ?? "Malformed If-Match header value.");
            return false;
        }

        if (condition.IsWildcard)
        {
            return true;
        }

        foreach (var tag in condition.EntityTags)
        {
            if (ETagHelper.TryParseETag(tag, out var version))
            {
                expectedRowVersion = version;
                return true;
            }
        }

        errorResult = Problem(
            StatusCodes.Status412PreconditionFailed,
            "concurrency.precondition_failed",
            "The If-Match header must contain a strong ETag with the row version or '*'.");
        return false;
    }

    private static IResult Problem(int statusCode, string code, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = code,
            Detail = detail
        };
        problem.Extensions["code"] = code;

        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
