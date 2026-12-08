using Construction.Kernel;

namespace Construction.Platform.Core.Domain.Tenancy;

public sealed class Tenant
{
    private Tenant() { }   // for EF

    public Guid Id { get; private set; }
    public string Code { get; private set; } = default!;
    public string? NameAr { get; private set; }
    public string? NameEn { get; private set; }
    public string Status { get; private set; } = "provisioning";
    public string PlanCode { get; private set; } = "starter";
    public string BaseCurrency { get; private set; } = "EGP";
    public string TimeZone { get; private set; } = "Africa/Cairo";
    public string DefaultLocale { get; private set; } = "ar";
    public string CountryCode { get; private set; } = "EG";
    public long PermissionsVersion { get; private set; } = 1;
    public long EntitlementsVersion { get; private set; } = 1;

    public static Tenant Create(Guid id, string code, string? nameAr, string? nameEn, string planCode)
    {
        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("platform.tenant_name_required");

        return new Tenant
        {
            Id = id,
            Code = code.ToLowerInvariant(),
            NameAr = nameAr,
            NameEn = nameEn,
            PlanCode = planCode,
        };
    }

    public static Tenant Create(
        Guid id,
        string code,
        string? nameAr,
        string? nameEn,
        string planCode,
        string baseCurrency,
        string timeZone,
        string defaultLocale,
        string countryCode)
    {
        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("platform.tenant_name_required");

        return new Tenant
        {
            Id = id,
            Code = code.Trim().ToLowerInvariant(),
            NameAr = nameAr?.Trim(),
            NameEn = nameEn?.Trim(),
            Status = "provisioning",
            PlanCode = planCode.Trim().ToLowerInvariant(),
            BaseCurrency = string.IsNullOrWhiteSpace(baseCurrency) ? "EGP" : baseCurrency.Trim().ToUpperInvariant(),
            TimeZone = string.IsNullOrWhiteSpace(timeZone) ? "Africa/Cairo" : timeZone.Trim(),
            DefaultLocale = string.IsNullOrWhiteSpace(defaultLocale) ? "ar" : defaultLocale.Trim().ToLowerInvariant(),
            CountryCode = string.IsNullOrWhiteSpace(countryCode) ? "EG" : countryCode.Trim().ToUpperInvariant(),
        };
    }

    public void Activate(string targetStatus = "active")
    {
        if (!string.Equals(Status, "provisioning", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleViolation(
                "platform.tenant_provisioning_invalid_state",
                $"Cannot activate tenant from status '{Status}'.");
        }

        if (targetStatus is not ("active" or "trial"))
        {
            throw new DomainRuleViolation(
                "platform.validation_failed",
                $"Invalid target status '{targetStatus}'.");
        }

        Status = targetStatus;
    }

    public void SetPlan(string planCode)
    {
        if (string.IsNullOrWhiteSpace(planCode))
        {
            throw new DomainRuleViolation("platform.validation_failed", "Plan code is required.");
        }

        PlanCode = planCode.Trim().ToLowerInvariant();
    }
}
