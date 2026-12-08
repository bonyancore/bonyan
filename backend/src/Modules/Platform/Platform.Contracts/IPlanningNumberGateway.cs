using System.Data.Common;

namespace Construction.Platform.Contracts;

/// <summary>Allocates a Planning document number in the caller's tenant-scoped transaction.</summary>
public interface IPlanningNumberGateway
{
    Task<string> AllocateAsync(DbConnection connection, DbTransaction transaction, string seriesCode,
        Guid recordId, CancellationToken cancellationToken = default);
}
