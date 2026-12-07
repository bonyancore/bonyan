using Construction.Core.Contracts;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;

namespace Construction.Core.Infrastructure.Application;

/// <summary>Asks every <see cref="IReferenceUsageProvider"/>. A provider that fails blocks the action (BR-COR-39).</summary>
internal sealed class ReferenceUsageChecker(IEnumerable<IReferenceUsageProvider> providers)
{
    public static ReferenceUsageChecker None { get; } = new([]);

    public async Task<Result<IReadOnlyList<ReferenceUsage>>> CheckAsync(
        string entityType, Guid entityId, CancellationToken ct)
    {
        var usages = new List<ReferenceUsage>();
        foreach (var provider in providers)
        {
            try
            {
                usages.Add(await provider.GetUsageAsync(entityType, entityId, ct).ConfigureAwait(false));
            }
#pragma warning disable CA1031 // Fail closed: any provider failure must block the action.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                return Result.Failure<IReadOnlyList<ReferenceUsage>>(Error.Conflict(
                    CoreErrorCodes.UsageCheckFailed,
                    $"Usage in module '{provider.Module}' could not be checked. Try again."));
            }
        }

        return Result.Success<IReadOnlyList<ReferenceUsage>>(usages);
    }
}
