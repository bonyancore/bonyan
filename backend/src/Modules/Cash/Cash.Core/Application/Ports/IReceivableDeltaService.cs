using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Domain;
using Construction.Kernel;

namespace Construction.Cash.Core.Application.Ports;

/// <summary>CSH-207: expected-date overrides, collection follow-ups and gated write-offs.</summary>
public interface IReceivableDeltaService
{
    Task<ReceivableDateOverride> OverrideExpectedDateAsync(
        Guid tenantId,
        Guid receivableId,
        DateOnly newExpectedDate,
        string reason,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReceivableDateOverride>> ListDateOverridesAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken cancellationToken = default);

    Task<ReceivableFollowUp> CreateFollowUpAsync(
        Guid tenantId,
        Guid receivableId,
        string? status,
        string? notes,
        DateOnly? nextFollowUpDate,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReceivableFollowUp>> ListFollowUpsAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken cancellationToken = default);

    Task<ReceivableFollowUp?> GetFollowUpAsync(
        Guid tenantId,
        Guid receivableId,
        Guid followUpId,
        CancellationToken cancellationToken = default);

    Task<ReceivableFollowUp> UpdateFollowUpAsync(
        Guid tenantId,
        Guid receivableId,
        Guid followUpId,
        string? status,
        string? notes,
        DateOnly? nextFollowUpDate,
        bool clearNextFollowUpDate,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task DeleteFollowUpAsync(
        Guid tenantId,
        Guid receivableId,
        Guid followUpId,
        CancellationToken cancellationToken = default);

    Task<Result<ReceivableWriteOff>> CreateWriteOffRequestAsync(
        Guid tenantId,
        Guid receivableId,
        decimal? amountBase,
        string reason,
        string? context,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReceivableWriteOff>> ListWriteOffsAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken cancellationToken = default);

    Task<ReceivableWriteOff?> GetWriteOffAsync(
        Guid tenantId,
        Guid writeOffId,
        CancellationToken cancellationToken = default);

    Task<ReceivableWriteOff> ExecuteWriteOffAsync(
        Guid tenantId,
        Guid writeOffId,
        Guid actorId,
        CancellationToken cancellationToken = default);
}
