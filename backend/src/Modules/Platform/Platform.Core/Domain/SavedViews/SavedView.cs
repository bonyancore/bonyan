using System.Text.Json;
using System.Text.RegularExpressions;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Domain.SavedViews;

/// <summary>
/// User-created saved filter/column/sort view scoped to a tenant, user, module, and view key (PLT-226/227).
/// Supports personal (<see cref="IsShared"/> = false) and tenant-shared (<see cref="IsShared"/> = true) views.
/// </summary>
public sealed partial class SavedView : ITenantScopedEntity
{
    public const int MaxModuleLength = 64;
    public const int MaxViewKeyLength = 120;
    public const int MaxNameLength = 120;
    public const int MaxStateJsonBytes = 32_768;

    private SavedView() { } // EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid UserId { get; private set; }
    public string Module { get; private set; } = string.Empty;
    public string ViewKey { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string StateJson { get; private set; } = "{}";
    public bool IsShared { get; private set; }
    public bool IsDefault { get; private set; }
    public int RowVersion { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static SavedView Create(
        Guid id,
        TenantId tenantId,
        Guid userId,
        string module,
        string viewKey,
        string name,
        string stateJson,
        bool isShared,
        bool isDefault,
        DateTimeOffset nowUtc)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.SavedViewValidationFailed, "Saved view id is required.");
        }

        if (tenantId.Value == Guid.Empty)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.SavedViewValidationFailed, "Tenant id is required.");
        }

        if (userId == Guid.Empty)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.SavedViewValidationFailed, "User id is required.");
        }

        return new SavedView
        {
            Id = id,
            TenantId = tenantId,
            UserId = userId,
            Module = NormalizeModule(module),
            ViewKey = NormalizeViewKey(viewKey),
            Name = NormalizeName(name),
            StateJson = NormalizeStateJson(stateJson),
            IsShared = isShared,
            IsDefault = isDefault,
            RowVersion = 1,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
    }

    public void Update(
        string? name,
        string? stateJson,
        bool? isShared,
        bool? isDefault,
        DateTimeOffset nowUtc)
    {
        if (name is not null)
        {
            Name = NormalizeName(name);
        }

        if (stateJson is not null)
        {
            StateJson = NormalizeStateJson(stateJson);
        }

        if (isShared.HasValue)
        {
            IsShared = isShared.Value;
        }

        if (isDefault.HasValue)
        {
            IsDefault = isDefault.Value;
        }

        RowVersion++;
        UpdatedAt = nowUtc;
    }

    public void SetDefault(bool isDefault, DateTimeOffset nowUtc)
    {
        if (IsDefault == isDefault)
        {
            return;
        }

        IsDefault = isDefault;
        RowVersion++;
        UpdatedAt = nowUtc;
    }

    public static string NormalizeModule(string module)
    {
        var trimmed = module?.Trim().ToLowerInvariant() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxModuleLength || !IdentifierRegex().IsMatch(trimmed))
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.SavedViewValidationFailed,
                "Module must be 1 to 64 lowercase alphanumeric, underscore, or hyphen characters.");
        }

        return trimmed;
    }

    public static string NormalizeViewKey(string viewKey)
    {
        var trimmed = viewKey?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxViewKeyLength || !ViewKeyRegex().IsMatch(trimmed))
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.SavedViewValidationFailed,
                "ViewKey must be 1 to 120 characters from A-Z, a-z, 0-9, '.', '_', or '-'.");
        }

        return trimmed;
    }

    public static string NormalizeName(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.SavedViewValidationFailed,
                $"Name must be between 1 and {MaxNameLength} characters.");
        }

        return trimmed;
    }

    public static string NormalizeStateJson(string stateJson)
    {
        if (string.IsNullOrWhiteSpace(stateJson))
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.SavedViewPayloadInvalid,
                "Saved view state JSON is required.");
        }

        var trimmed = stateJson.Trim();
        if (System.Text.Encoding.UTF8.GetByteCount(trimmed) > MaxStateJsonBytes)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.SavedViewPayloadInvalid,
                $"Saved view state JSON cannot exceed {MaxStateJsonBytes} bytes.");
        }

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new DomainRuleViolation(
                    PlatformErrorCodes.SavedViewPayloadInvalid,
                    "Saved view state payload must be a JSON object.");
            }

            return JsonSerializer.Serialize(doc.RootElement);
        }
        catch (JsonException)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.SavedViewPayloadInvalid,
                "Saved view state payload must be valid JSON.");
        }
    }

    [GeneratedRegex("^[a-z0-9_-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex("^[a-zA-Z0-9._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ViewKeyRegex();
}
