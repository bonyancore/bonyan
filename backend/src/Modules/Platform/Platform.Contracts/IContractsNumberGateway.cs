using System.Data.Common;

namespace Construction.Platform.Contracts;

/// <summary>
/// Allocates gapless <c>CT</c> client contract numbers via Platform's PLT-206 number allocator
/// within the caller's database transaction.
/// </summary>
public interface IContractsNumberGateway
{
    Task<string> AllocateContractNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid contractId,
        CancellationToken cancellationToken = default);
}
