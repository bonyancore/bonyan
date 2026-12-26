using Construction.Kernel;

namespace Construction.Api.Observability;

/// <summary>
/// Adds <c>tenant_id</c> to the logging scope after authentication has populated the user's
/// <c>tid</c> claim. Runs after <c>UseAuthentication</c> so logs emitted by downstream handlers
/// include both <c>correlation_id</c> and <c>tenant_id</c>.
/// </summary>
public sealed class TenantLogScopeMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantLogScopeMiddleware> _logger;

    public TenantLogScopeMiddleware(RequestDelegate next, ILogger<TenantLogScopeMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var tenantId = context.User.FindFirst("tid")?.Value;
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            [Correlation.TenantIdKey] = tenantId
        });

        await _next(context).ConfigureAwait(false);
    }
}
