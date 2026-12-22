using Construction.Closeout.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Closeout.Core.Application;

public interface IHandoverPackageService
{
    Task<Result<HandoverPackageDto>> CompleteAsync(Guid actorId, CompleteHandoverRequest request, CancellationToken cancellationToken = default);
}