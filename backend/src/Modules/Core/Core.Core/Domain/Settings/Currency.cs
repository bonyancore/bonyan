using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Settings;

public sealed class Currency : ITenantScopedEntity, IAuditableEntity
{
    private Currency() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string? Symbol { get; private set; }
    public int Decimals { get; private set; } = 2;
    public bool IsEnabled { get; private set; } = true;

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Currency Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        string? symbol = null,
        int decimals = 2,
        bool isEnabled = true)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        }
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Currency code is required.", nameof(code));
        }
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
        {
            throw new ArgumentException("Arabic and English names are required.", nameof(nameAr));
        }
        if (decimals < 0 || decimals > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(decimals));
        }

        return new Currency
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim().ToUpperInvariant(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            Symbol = string.IsNullOrWhiteSpace(symbol) ? null : symbol.Trim(),
            Decimals = decimals,
            IsEnabled = isEnabled
        };
    }

    public void Update(string nameAr, string nameEn, string? symbol, int decimals, bool isEnabled)
    {
        if (!string.IsNullOrWhiteSpace(nameAr))
        {
            NameAr = nameAr.Trim();
        }
        if (!string.IsNullOrWhiteSpace(nameEn))
        {
            NameEn = nameEn.Trim();
        }
        Symbol = string.IsNullOrWhiteSpace(symbol) ? null : symbol.Trim();
        if (decimals < 0 || decimals > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(decimals));
        }
        Decimals = decimals;
        IsEnabled = isEnabled;
    }

    public void SetEnabled(bool isEnabled) => IsEnabled = isEnabled;
}
