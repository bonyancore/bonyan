namespace Construction.Procurement.Contracts;

public interface IProcurementPipelineQuery
{
    Task<ProcurementPipelineSummary> GetPipelineAsync(Guid projectId, CancellationToken ct = default);
}

public sealed record ProcurementPipelineSummary(
    Guid ProjectId,
    int Requested,
    int Ordered,
    int Delivered,
    int Invoiced);
