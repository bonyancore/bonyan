using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Append-only retention ledger entry (<c>contracts.retention_ledger</c>, Spec 09 §4.23, §6.4 BR-CON-19).
/// </summary>
public sealed class RetentionLedgerEntry : ITenantScopedEntity
{
    private RetentionLedgerEntry() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ContractId { get; private set; }
    public RetentionLedgerEntryType EntryType { get; private set; }
    public decimal Amount { get; private set; }
    public decimal BalanceAfter { get; private set; }
    public Guid? ApplicationId { get; private set; }
    public Guid? ReleaseId { get; private set; }
    public DateOnly EntryDate { get; private set; }
    public Guid? ReversesEntryId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public Guid? CreatedBy { get; private set; }

    public static Result<RetentionLedgerEntry> CreateHeld(
        TenantId tenantId,
        Guid contractId,
        Guid applicationId,
        decimal amount,
        decimal previousBalance,
        DateOnly entryDate,
        Guid actorId,
        DateTimeOffset now)
    {
        if (applicationId == Guid.Empty)
        {
            return Result.Failure<RetentionLedgerEntry>(Error.Validation(
                ContractsErrorCodes.CalcInvalidInput,
                "ApplicationId is required for held retention entries."));
        }

        var normalized = Round4(amount);
        if (normalized <= 0m)
        {
            return Result.Failure<RetentionLedgerEntry>(Error.Validation(
                ContractsErrorCodes.CalcInvalidInput,
                "Held retention amount must be positive."));
        }

        var balanceAfter = Round4(previousBalance + normalized);
        return Result.Success(new RetentionLedgerEntry
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ContractId = contractId,
            EntryType = RetentionLedgerEntryType.Held,
            Amount = normalized,
            BalanceAfter = balanceAfter,
            ApplicationId = applicationId,
            ReleaseId = null,
            EntryDate = entryDate,
            ReversesEntryId = null,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId
        });
    }

    public static Result<RetentionLedgerEntry> CreateReleased(
        TenantId tenantId,
        Guid contractId,
        Guid releaseId,
        decimal amount,
        decimal previousBalance,
        DateOnly entryDate,
        Guid actorId,
        DateTimeOffset now)
    {
        if (releaseId == Guid.Empty)
        {
            return Result.Failure<RetentionLedgerEntry>(Error.Validation(
                ContractsErrorCodes.CalcInvalidInput,
                "ReleaseId is required for released retention entries."));
        }

        var normalized = Round4(amount);
        if (normalized <= 0m)
        {
            return Result.Failure<RetentionLedgerEntry>(Error.Validation(
                ContractsErrorCodes.CalcInvalidInput,
                "Released retention amount must be positive."));
        }

        var balanceAfter = Round4(previousBalance - normalized);
        if (balanceAfter < 0m)
        {
            return Result.Failure<RetentionLedgerEntry>(Error.Validation(
                ContractsErrorCodes.ReleaseExceedsBalance,
                ContractsErrorCodes.English(ContractsErrorCodes.ReleaseExceedsBalance)));
        }

        return Result.Success(new RetentionLedgerEntry
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ContractId = contractId,
            EntryType = RetentionLedgerEntryType.Released,
            Amount = normalized,
            BalanceAfter = balanceAfter,
            ApplicationId = null,
            ReleaseId = releaseId,
            EntryDate = entryDate,
            ReversesEntryId = null,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId
        });
    }

    public static Result<RetentionLedgerEntry> CreateReversal(
        TenantId tenantId,
        RetentionLedgerEntry originalEntry,
        decimal previousBalance,
        DateOnly entryDate,
        Guid actorId,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(originalEntry);

        if (originalEntry.EntryType == RetentionLedgerEntryType.Reversal)
        {
            return Result.Failure<RetentionLedgerEntry>(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                "Cannot reverse a reversal ledger entry."));
        }

        var delta = originalEntry.EntryType == RetentionLedgerEntryType.Held
            ? -originalEntry.Amount
            : originalEntry.Amount;

        var balanceAfter = Round4(previousBalance + delta);
        if (balanceAfter < 0m)
        {
            return Result.Failure<RetentionLedgerEntry>(Error.Validation(
                ContractsErrorCodes.ReleaseExceedsBalance,
                ContractsErrorCodes.English(ContractsErrorCodes.ReleaseExceedsBalance)));
        }

        return Result.Success(new RetentionLedgerEntry
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ContractId = originalEntry.ContractId,
            EntryType = RetentionLedgerEntryType.Reversal,
            Amount = originalEntry.Amount,
            BalanceAfter = balanceAfter,
            ApplicationId = originalEntry.ApplicationId,
            ReleaseId = originalEntry.ReleaseId,
            EntryDate = entryDate,
            ReversesEntryId = originalEntry.Id,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId
        });
    }

    private static decimal Round4(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
