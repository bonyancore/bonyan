using System.Diagnostics;
using Construction.Kernel;

namespace Construction.Api.Observability;

/// <summary>
/// Reads, validates and echoes <c>X-Correlation-ID</c>. A missing, malformed or oversized value
/// is replaced with a new UUID. The resolved value is echoed on the response, attached to the
/// current <see cref="Activity"/> and added to the logging scope for the request.
/// </summary>
public sealed class CorrelationIdMiddleware
{
    public const int MaxLength = 64;

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var incoming = context.Request.Headers[Correlation.HeaderName].ToString();
        var correlationId = IsValid(incoming) ? incoming : Guid.NewGuid().ToString("N");

        context.Response.Headers[Correlation.HeaderName] = correlationId;

        var activity = Activity.Current;
        activity?.SetTag(Correlation.CorrelationIdKey, correlationId);
        activity?.SetBaggage(Correlation.CorrelationIdKey, correlationId);

        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            [Correlation.CorrelationIdKey] = correlationId
        });

        await _next(context).ConfigureAwait(false);
    }

    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_' and not '.')
            {
                return false;
            }
        }

        return true;
    }
}
