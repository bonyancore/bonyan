using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Projects;

public static class ReadinessSeverities
{
    public const string Blocker = "blocker";
    public const string Warning = "warning";
}

public static class ReadinessResults
{
    public const string Pass = "pass";
    public const string Fail = "fail";
    public const string NotApplicable = "not_applicable";
}

/// <summary>
/// Cached result of one readiness check (Spec 02 §4.2.3). It is a cache: activation always
/// evaluates again (BR-COR-16).
/// </summary>
public sealed class ProjectReadinessCheck : ITenantScopedEntity
{
    private ProjectReadinessCheck() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public string CheckKey { get; private set; } = default!;
    public string Provider { get; private set; } = default!;
    public string StepKey { get; private set; } = default!;
    public string Severity { get; private set; } = default!;
    public string Result { get; private set; } = default!;
    public string MessageCode { get; private set; } = default!;

    /// <summary>JSON object with the message parameters.</summary>
    public string Params { get; private set; } = "{}";

    public DateTimeOffset EvaluatedAt { get; private set; }

    public bool IsBlocker => Severity == ReadinessSeverities.Blocker && Result == ReadinessResults.Fail;

    public static ProjectReadinessCheck Create(
        Guid id, TenantId tenantId, Guid projectId, string checkKey, string provider, string stepKey,
        string severity, string result, string messageCode, string? parameters, DateTimeOffset evaluatedAt)
    {
        if (id == Guid.Empty || projectId == Guid.Empty)
            throw new ArgumentException("Ids cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        ArgumentException.ThrowIfNullOrWhiteSpace(checkKey);

        var check = new ProjectReadinessCheck
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            CheckKey = checkKey
        };
        check.Update(provider, stepKey, severity, result, messageCode, parameters, evaluatedAt);
        return check;
    }

    public void Update(
        string provider, string stepKey, string severity, string result,
        string messageCode, string? parameters, DateTimeOffset evaluatedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(messageCode);
        if (!SetupSteps.All.Contains(stepKey))
            throw new ArgumentException($"Unknown setup step: {stepKey}", nameof(stepKey));
        if (severity is not (ReadinessSeverities.Blocker or ReadinessSeverities.Warning))
            throw new ArgumentException($"Unknown severity: {severity}", nameof(severity));
        if (result is not (ReadinessResults.Pass or ReadinessResults.Fail or ReadinessResults.NotApplicable))
            throw new ArgumentException($"Unknown result: {result}", nameof(result));

        Provider = provider;
        StepKey = stepKey;
        Severity = severity;
        Result = result;
        MessageCode = messageCode;
        Params = string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters;
        EvaluatedAt = evaluatedAt;
    }
}
