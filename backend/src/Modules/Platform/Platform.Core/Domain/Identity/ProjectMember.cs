using System.Text.Json;
using System.Text.RegularExpressions;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Platform.Core.Domain.Identity;

/// <summary>
/// Represents a user's membership and scoped permissions/limits on a specific project
/// (<c>platform.project_members</c>, Spec 01 §4.3, BR-PLT-10/12/13/17/19).
/// </summary>
public sealed partial class ProjectMember : ITenantScopedEntity
{
    public const string DefaultCreatorRoleCode = "project_manager";
    public const string EmptyLimitsJson = "{}";

    private ProjectMember() { } // EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>
    /// Subset of the user's tenant role codes applying on this project.
    /// Empty array means all of the user's active tenant roles apply (Spec 01 §4.3, BR-PLT-10).
    /// </summary>
    public string[] RoleCodes { get; private set; } = [];

    /// <summary>
    /// JSONB map of record type to per-project amount limit override (Spec 01 §4.3, BR-PLT-19).
    /// Format: <c>{"procurement.purchase_order":{"maxAmount":250000,"currency":"EGP"}}</c>.
    /// </summary>
    public string LimitsJson { get; private set; } = EmptyLimitsJson;

    /// <summary>
    /// Per-project override of default hidden cost fields (<c>null</c> = follow policy, BR-PLT-17).
    /// </summary>
    public bool? CanSeeCosts { get; private set; }

    public Guid AddedBy { get; private set; }
    public DateTimeOffset AddedAt { get; private set; }

    /// <summary>
    /// Inclusive business end date in tenant local timezone (<c>Africa/Cairo</c> default).
    /// Active when <c>ended_on IS NULL OR ended_on &gt;= today</c> (BR-PLT-12, BR-PLT-13).
    /// </summary>
    public DateOnly? EndedOn { get; private set; }

    public uint RowVersion { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ProjectMember Create(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        Guid userId,
        IEnumerable<string>? roleCodes,
        string? limitsJson,
        bool? canSeeCosts,
        Guid addedBy,
        DateTimeOffset nowUtc,
        DateOnly? endedOn = null)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolation("platform.validation_failed", "Membership id is required.");
        }

        if (tenantId.Value == Guid.Empty)
        {
            throw new DomainRuleViolation("platform.validation_failed", "Tenant id is required.");
        }

        if (projectId == Guid.Empty)
        {
            throw new DomainRuleViolation("platform.validation_failed", "Project id is required.");
        }

        if (userId == Guid.Empty)
        {
            throw new DomainRuleViolation("platform.validation_failed", "User id is required.");
        }

        if (addedBy == Guid.Empty)
        {
            throw new DomainRuleViolation("platform.validation_failed", "AddedBy user id is required.");
        }

        var normalizedRoles = NormalizeRoleCodes(roleCodes);
        var normalizedLimits = NormalizeLimitsJson(limitsJson);

        return new ProjectMember
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            UserId = userId,
            RoleCodes = normalizedRoles,
            LimitsJson = normalizedLimits,
            CanSeeCosts = canSeeCosts,
            AddedBy = addedBy,
            AddedAt = nowUtc,
            EndedOn = endedOn,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
    }

    public bool IsActiveOn(DateOnly tenantToday) =>
        EndedOn is null || EndedOn.Value >= tenantToday;

    public void Update(
        IEnumerable<string>? roleCodes,
        bool hasRoleCodes,
        string? limitsJson,
        bool hasLimits,
        bool? canSeeCosts,
        bool hasCanSeeCosts,
        DateOnly? endedOn,
        bool hasEndedOn,
        DateTimeOffset nowUtc)
    {
        if (hasRoleCodes)
        {
            RoleCodes = NormalizeRoleCodes(roleCodes);
        }

        if (hasLimits)
        {
            LimitsJson = NormalizeLimitsJson(limitsJson);
        }

        if (hasCanSeeCosts)
        {
            CanSeeCosts = canSeeCosts;
        }

        if (hasEndedOn)
        {
            EndedOn = endedOn;
        }

        UpdatedAt = nowUtc;
    }

    public void EndMembership(DateOnly endedOn, DateTimeOffset nowUtc)
    {
        EndedOn = endedOn;
        UpdatedAt = nowUtc;
    }

    public static string[] NormalizeRoleCodes(IEnumerable<string>? roleCodes)
    {
        if (roleCodes is null)
        {
            return [];
        }

        var normalized = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in roleCodes)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new DomainRuleViolation("platform.validation_failed", "Role code cannot be blank.");
            }

            var code = raw.Trim().ToLowerInvariant();
            if (code.Length > 100 || !RoleCodeRegex().IsMatch(code))
            {
                throw new DomainRuleViolation(
                    "platform.validation_failed",
                    $"Invalid role code '{raw}'.");
            }

            normalized.Add(code);
        }

        return normalized.OrderBy(c => c, StringComparer.Ordinal).ToArray();
    }

    public static string NormalizeLimitsJson(string? limitsJson)
    {
        if (string.IsNullOrWhiteSpace(limitsJson))
        {
            return EmptyLimitsJson;
        }

        using var doc = JsonDocument.Parse(limitsJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new DomainRuleViolation(
                "platform.validation_failed",
                "Limits must be a JSON object keyed by record type.");
        }

        var canonical = new SortedDictionary<string, ProjectMemberLimitValue>(StringComparer.Ordinal);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            var recordType = prop.Name.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(recordType) || recordType.Length > 150)
            {
                throw new DomainRuleViolation(
                    "platform.validation_failed",
                    $"Invalid limit record type '{prop.Name}'.");
            }

            if (prop.Value.ValueKind != JsonValueKind.Object)
            {
                throw new DomainRuleViolation(
                    "platform.validation_failed",
                    $"Limit entry for '{recordType}' must be an object with maxAmount and currency.");
            }

            if (!TryGetPropertyCaseInsensitive(prop.Value, "maxAmount", out var maxAmountProp)
                || !maxAmountProp.TryGetDecimal(out var maxAmount)
                || maxAmount < 0m)
            {
                throw new DomainRuleViolation(
                    "platform.validation_failed",
                    $"Limit maxAmount for '{recordType}' must be a non-negative decimal.");
            }

            if (!TryGetPropertyCaseInsensitive(prop.Value, "currency", out var currencyProp)
                || currencyProp.ValueKind != JsonValueKind.String)
            {
                throw new DomainRuleViolation(
                    "platform.validation_failed",
                    $"Limit currency for '{recordType}' is required.");
            }

            var currency = currencyProp.GetString()?.Trim().ToUpperInvariant() ?? string.Empty;
            if (!CurrencyRegex().IsMatch(currency))
            {
                throw new DomainRuleViolation(
                    "platform.validation_failed",
                    $"Limit currency '{currency}' for '{recordType}' must be a 3-letter ISO code.");
            }

            canonical[recordType] = new ProjectMemberLimitValue(maxAmount, currency);
        }

        return JsonSerializer.Serialize(canonical, LimitSerializerOptions);
    }

    public IReadOnlyDictionary<string, ProjectMemberLimitValue> ParseLimits()
    {
        if (string.IsNullOrWhiteSpace(LimitsJson) || LimitsJson == EmptyLimitsJson)
        {
            return new Dictionary<string, ProjectMemberLimitValue>(StringComparer.Ordinal);
        }

        return JsonSerializer.Deserialize<Dictionary<string, ProjectMemberLimitValue>>(LimitsJson, LimitSerializerOptions)
            ?? new Dictionary<string, ProjectMemberLimitValue>(StringComparer.Ordinal);
    }

    private static bool TryGetPropertyCaseInsensitive(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value))
        {
            return true;
        }

        foreach (var prop in element.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static readonly JsonSerializerOptions LimitSerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [GeneratedRegex("^[a-z][a-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex RoleCodeRegex();

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyRegex();
}

public sealed record ProjectMemberLimitValue(decimal MaxAmount, string Currency);
