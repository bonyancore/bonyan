using Construction.Platform.Contracts.Audit;
using Construction.Platform.Core.Application.Audit;

namespace Construction.Platform.Infrastructure.Audit;

/// <summary>
/// Composite fail-closed dispatcher for <see cref="IAuditRecordAccessChecker"/>.
/// Any <c>entityType</c> without a registered handler returns <c>false</c> (HTTP 403).
/// </summary>
public sealed class CompositeAuditRecordAccessChecker(IEnumerable<IAuditRecordAccessChecker> checkers)
    : IAuditRecordAccessEvaluator
{
    private readonly IReadOnlyList<IAuditRecordAccessChecker> _checkers =
        checkers?.ToArray() ?? throw new ArgumentNullException(nameof(checkers));

    public async Task<bool> CanReadRecordAsync(
        Guid tenantId,
        Guid actorUserId,
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || actorUserId == Guid.Empty || string.IsNullOrWhiteSpace(entityType))
        {
            return false;
        }

        var normalized = entityType.Trim();
        var handler = _checkers.FirstOrDefault(c => c.CanHandle(normalized));
        if (handler is null)
        {
            // Fail closed for unregistered entity types (Spec 01 §6.4 BR-PLT-36).
            return false;
        }

        return await handler.CanReadRecordAsync(tenantId, actorUserId, normalized, entityId, cancellationToken)
            .ConfigureAwait(false);
    }
}
