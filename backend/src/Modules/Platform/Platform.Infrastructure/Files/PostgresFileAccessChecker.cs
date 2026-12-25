using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Files;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Files;

/// <summary>
/// Singleton, fail-closed record-level access checker for linked files (PLT-218a).
/// Creates an async scope per check via <see cref="IServiceScopeFactory"/> so root-scope options
/// validation (<c>FileAdapterReadiness</c>) never captures scoped database or policy dependencies.
/// </summary>
public sealed class PostgresFileAccessChecker(
    IServiceScopeFactory scopeFactory,
    ILogger<PostgresFileAccessChecker> logger) : IFileAccessChecker
{
    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
    private readonly ILogger<PostgresFileAccessChecker> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<bool> CanReadLinkedRecordAsync(
        Guid tenantId,
        string entityType,
        Guid entityId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty
            || userId == Guid.Empty
            || entityId == Guid.Empty
            || string.IsNullOrWhiteSpace(entityType))
        {
            return false;
        }

        var normalized = entityType.Trim();

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var tenantSetter = scope.ServiceProvider.GetService<ITenantSetter>();
            using var tenantScope = tenantSetter?.BeginScope(TenantId.From(tenantId));

            var matchingPolicies = scope.ServiceProvider
                .GetServices<IFileLinkedRecordAccessPolicy>()
                .Where(p => p.CanHandle(normalized))
                .ToArray();

            if (matchingPolicies.Length > 0)
            {
                foreach (var policy in matchingPolicies)
                {
                    if (!await policy.CanReadAsync(tenantId, normalized, entityId, userId, cancellationToken)
                            .ConfigureAwait(false))
                    {
                        return false;
                    }
                }

                return true;
            }

            if (string.Equals(normalized, "project", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, "core.project", StringComparison.OrdinalIgnoreCase))
            {
                var projectVisibility = scope.ServiceProvider.GetRequiredService<IProjectVisibilityService>();
                return await projectVisibility
                    .CanAccessProjectAsync(tenantId, userId, entityId, cancellationToken)
                    .ConfigureAwait(false);
            }

            _logger.LogWarning(
                "No file access policy registered for entity type '{EntityType}'; denying access (fail-closed).",
                normalized);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "File access check failed for entity type '{EntityType}' ({EntityId}); denying access (fail-closed).",
                normalized,
                entityId);
            return false;
        }
    }
}
