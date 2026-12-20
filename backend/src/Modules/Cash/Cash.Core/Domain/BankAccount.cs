using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// Simple company bank account register for Cash Flow R1 (Phase 6.2 / Spec 10).
/// Account numbers and IBANs are masked for roles without management permission.
/// </summary>
public sealed class BankAccount
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string AccountName { get; private set; } = string.Empty;
    public string BankName { get; private set; } = string.Empty;
    public string Currency { get; private set; } = "EGP";
    public string AccountNumber { get; private set; } = string.Empty;
    public string? Iban { get; private set; }
    public string? Branch { get; private set; }
    public decimal OpeningBalance { get; private set; }
    public DateOnly? OpeningBalanceDate { get; private set; }
    public bool IsDefault { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string? Notes { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private BankAccount() { }

    public static BankAccount Create(
        Guid tenantId,
        string accountName,
        string bankName,
        string currency,
        string accountNumber,
        string? iban,
        string? branch,
        decimal openingBalance,
        DateOnly? openingBalanceDate,
        bool isDefault,
        string? notes,
        Guid actorId,
        IClock clock)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(accountName)) throw new ArgumentException("Account name is required.", nameof(accountName));
        if (string.IsNullOrWhiteSpace(bankName)) throw new ArgumentException("Bank name is required.", nameof(bankName));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A 3-letter currency code is required.", nameof(currency));
        if (string.IsNullOrWhiteSpace(accountNumber)) throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var now = clock.UtcNow;
        return new BankAccount
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            AccountName = accountName.Trim(),
            BankName = bankName.Trim(),
            Currency = currency.Trim().ToUpperInvariant(),
            AccountNumber = accountNumber.Trim(),
            Iban = string.IsNullOrWhiteSpace(iban) ? null : iban.Trim().ToUpperInvariant(),
            Branch = string.IsNullOrWhiteSpace(branch) ? null : branch.Trim(),
            OpeningBalance = decimal.Round(openingBalance, 4, MidpointRounding.AwayFromZero),
            OpeningBalanceDate = openingBalanceDate,
            IsDefault = isDefault,
            IsActive = true,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedBy = actorId,
            UpdatedAt = now
        };
    }

    public void Update(
        string? accountName,
        string? bankName,
        string? branch,
        decimal? openingBalance,
        DateOnly? openingBalanceDate,
        bool? isDefault,
        string? notes,
        Guid actorId,
        IClock clock)
    {
        if (accountName is not null)
        {
            if (string.IsNullOrWhiteSpace(accountName)) throw new ArgumentException("Account name cannot be empty.", nameof(accountName));
            AccountName = accountName.Trim();
        }
        if (bankName is not null)
        {
            if (string.IsNullOrWhiteSpace(bankName)) throw new ArgumentException("Bank name cannot be empty.", nameof(bankName));
            BankName = bankName.Trim();
        }
        if (branch is not null) Branch = string.IsNullOrWhiteSpace(branch) ? null : branch.Trim();
        if (openingBalance.HasValue) OpeningBalance = decimal.Round(openingBalance.Value, 4, MidpointRounding.AwayFromZero);
        if (openingBalanceDate.HasValue) OpeningBalanceDate = openingBalanceDate.Value;
        if (isDefault.HasValue) IsDefault = isDefault.Value;
        if (notes is not null) Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void Deactivate(Guid actorId, IClock clock)
    {
        IsActive = false;
        IsDefault = false;
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public string FormatAccountNumber(bool unmasked)
    {
        if (unmasked) return AccountNumber;
        var clean = AccountNumber.Trim();
        return clean.Length <= 4 ? "****" : $"****{clean[^4..]}";
    }
}
