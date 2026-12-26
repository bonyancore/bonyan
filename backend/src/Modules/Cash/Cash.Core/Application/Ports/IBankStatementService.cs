using Construction.Cash.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Cash.Core.Application.Ports;

/// <summary>CSH-212: bank statement import, matching, reconciliation and export.</summary>
public interface IBankStatementService
{
    Task<Result<BankStatementDto>> ImportAsync(
        Guid tenantId,
        ImportBankStatementRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<BankStatementDto>> AutoMatchAsync(
        Guid tenantId,
        Guid statementId,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<BankStatementDto>> ManualMatchAsync(
        Guid tenantId,
        Guid statementId,
        Guid lineId,
        ManualMatchBankStatementLineRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<BankStatementDto?> GetAsync(
        Guid tenantId,
        Guid statementId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BankStatementDto>> ListAsync(
        Guid tenantId,
        Guid? bankAccountId,
        CancellationToken cancellationToken = default);

    Task<Result<BankStatementExportFile>> ExportAsync(
        Guid tenantId,
        Guid statementId,
        string? format,
        CancellationToken cancellationToken = default);
}
