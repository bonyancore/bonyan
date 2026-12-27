using System.Globalization;
using Construction.Kernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Construction.Web.RateLimiting;

/// <summary>
/// Writes the canonical PLT-233 429 Problem Details response. It matches the existing
/// shared rate-limit contract and does not change legacy policy behavior.
/// </summary>
public static class RateLimitProblemWriter
{
    private const string ErrorTypeBaseUri = "https://construction.example.com/errors/";

    public static async Task WriteRateLimitProblemAsync(
        HttpContext context,
        TimeSpan? retryAfter,
        CancellationToken cancellationToken = default)
    {
        if (context.Response.HasStarted || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (retryAfter.HasValue)
        {
            var seconds = (long)Math.Ceiling(retryAfter.Value.TotalSeconds);
            if (seconds >= 1 && seconds <= int.MaxValue)
            {
                context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            }
        }

        var problem = new ProblemDetails
        {
            Type = ErrorTypeBaseUri + "rate-limit-exceeded",
            Title = Error.RateLimitExceededCode,
            Detail = "Too many requests. Please wait before retrying.",
            Status = StatusCodes.Status429TooManyRequests
        };
        problem.Extensions["code"] = Error.RateLimitExceededCode;

        await context.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    }

    public static async Task WriteAmbiguousRequestAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.Response.HasStarted || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        var problem = new ProblemDetails
        {
            Type = ErrorTypeBaseUri + "invalid-request",
            Title = "invalid_request",
            Detail = "The request contains duplicate security-sensitive properties.",
            Status = StatusCodes.Status400BadRequest
        };
        problem.Extensions["code"] = "invalid_request";

        await context.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    }

    public static async Task WriteClientIpUnavailableAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.Response.HasStarted || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        var problem = new ProblemDetails
        {
            Type = ErrorTypeBaseUri + "client-ip-unavailable",
            Title = "client_ip_unavailable",
            Detail = "A trusted client IP address could not be established for this request.",
            Status = StatusCodes.Status503ServiceUnavailable
        };
        problem.Extensions["code"] = "client_ip_unavailable";

        await context.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    }
}
