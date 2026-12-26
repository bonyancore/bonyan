using Construction.Cash.Contracts;
using Construction.Kernel;
using Microsoft.AspNetCore.Http;

namespace Construction.Cash.Api;

internal static class CashEndpointErrors
{
    public static IResult FromError(Error error)
    {
        var statusCode = error.Type switch
        {
            ErrorType.Validation or ErrorType.BadRequest => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict or ErrorType.PreconditionFailed => StatusCodes.Status409Conflict,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Json(new
        {
            code = error.Code,
            message = error.Message,
            messageAr = CashErrorCodes.Arabic(error.Code)
        }, statusCode: statusCode);
    }

    public static IResult FromDomain(DomainRuleViolation error, int statusCode = StatusCodes.Status409Conflict) =>
        Results.Json(new
        {
            code = error.Code,
            message = error.Message,
            messageAr = CashErrorCodes.Arabic(error.Code)
        }, statusCode: statusCode);

    public static IResult Code(string code, int statusCode = StatusCodes.Status400BadRequest) =>
        Results.Json(new
        {
            code,
            message = CashErrorCodes.English(code),
            messageAr = CashErrorCodes.Arabic(code)
        }, statusCode: statusCode);
}
