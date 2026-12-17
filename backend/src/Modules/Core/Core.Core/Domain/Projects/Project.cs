using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Projects;

/// <summary>
/// Project aggregate (Spec 02 §4.2.1: core.projects).
/// Lifecycle follows §5.1; business rules BR-COR-10, BR-COR-11.
/// Guards that need other modules' data (readiness, usage, close providers)
/// are NOT evaluated here; the application layer does that before calling the actions.
/// </summary>
public sealed class Project : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Project() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string? NameEn { get; private set; }
    public ProjectType ProjectType { get; private set; }
    public ProjectStatus Status { get; private set; }
    public string ContractCurrency { get; private set; } = default!;
    public Guid? ClientPartyId { get; private set; }
    public DateOnly? PlannedStartDate { get; private set; }
    public DateOnly? PlannedEndDate { get; private set; }
    public DateOnly? ActualStartDate { get; private set; }
    public ProjectOriginType OriginType { get; private set; }
    public Guid? OriginId { get; private set; }
    public string? HoldReason { get; private set; }
    public DateTimeOffset? ActivatedAt { get; private set; }

    public DateOnly? ActualEndDate { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public string? CloseReason { get; private set; }

    // Contract, site and setup details (Spec 02 §4.2.1). Optional until the project is activated.
    public Guid? ConsultantPartyId { get; private set; }
    public ContractType? ContractType { get; private set; }
    public decimal? ContractValueAmount { get; private set; }
    public string? ContractValueSource { get; private set; }
    public bool ContractValueIncludesVat { get; private set; }
    public Guid? VatTaxCodeId { get; private set; }
    public string? Address { get; private set; }
    public string? City { get; private set; }
    public string? Governorate { get; private set; }
    public string CountryCode { get; private set; } = DefaultCountryCode;
    public decimal? Latitude { get; private set; }
    public decimal? Longitude { get; private set; }
    public string SiteTimezone { get; private set; } = DefaultSiteTimezone;
    public decimal? GrossFloorAreaM2 { get; private set; }
    public Guid? TradeTemplateId { get; private set; }
    public bool SiteRolesSeeCosts { get; private set; }
    public string CurrentSetupStep { get; private set; } = SetupSteps.Details;
    public string? GoLiveOverrideReason { get; private set; }
    public Guid? GoLiveOverrideBy { get; private set; }

    /// <summary>Used when the tenant has no company default yet (the spec defaults come from tenant settings).</summary>
    public const string DefaultCountryCode = "EG";
    public const string DefaultSiteTimezone = "Africa/Cairo";

    // IConcurrencyVersioned
    public uint RowVersion { get; set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    /// <summary>
    /// Manual creation: the project starts in Setup (Spec 02 §5.1).
    /// The code comes from the PRJ number series and is assigned by the caller (BR-COR-10).
    /// Client and planned dates are required later, at StartSetup/Activate (BR-COR-11).
    /// </summary>
    public static Project Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        ProjectType projectType,
        string contractCurrency,
        string? nameEn = null,
        Guid? clientPartyId = null,
        DateOnly? plannedStartDate = null,
        DateOnly? plannedEndDate = null) =>
        Build(id, tenantId, code, nameAr, projectType, contractCurrency, nameEn,
            clientPartyId, plannedStartDate, plannedEndDate,
            ProjectStatus.Setup, ProjectOriginType.Manual, originId: null);

    /// <summary>
    /// Draft created from a won tender (Spec 02 §5.1, BR-COR-13). May be incomplete.
    /// </summary>
    public static Project CreateDraft(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        ProjectType projectType,
        string contractCurrency,
        Guid tenderId,
        string? nameEn = null,
        Guid? clientPartyId = null,
        DateOnly? plannedStartDate = null,
        DateOnly? plannedEndDate = null)
    {
        if (tenderId == Guid.Empty)
            throw new ArgumentException("Tender id cannot be empty.", nameof(tenderId));

        return Build(id, tenantId, code, nameAr, projectType, contractCurrency, nameEn,
            clientPartyId, plannedStartDate, plannedEndDate,
            ProjectStatus.Draft, ProjectOriginType.Tender, tenderId);
    }

    /// <summary>
    /// Edits the project details (PATCH). Only the values that are passed change; a closed or
    /// cancelled project is read-only (<c>core.project_closed</c>). Dates are validated against
    /// the values the project ends up with, so changing one date cannot break the other.
    /// </summary>
    public void UpdateDetails(ProjectDetailsUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);

        if (Status is ProjectStatus.Closed or ProjectStatus.Cancelled)
            throw new DomainRuleViolation("core.project_closed");

        // Spec 02 §5.1: a held project takes no edits until it resumes.
        if (Status == ProjectStatus.OnHold)
            throw new DomainRuleViolation("core.project_on_hold");

        var nameAr = update.NameAr is null ? NameAr : update.NameAr.Trim();
        if (string.IsNullOrWhiteSpace(nameAr))
            throw new DomainRuleViolation("core.project_name_required");

        var start = update.PlannedStartDate ?? PlannedStartDate;
        var end = update.PlannedEndDate ?? PlannedEndDate;
        if (start is not null && end is not null && end < start)
            throw new DomainRuleViolation("core.project_dates_invalid");

        if (update.ClientPartyId == Guid.Empty || update.ConsultantPartyId == Guid.Empty)
            throw new DomainRuleViolation("core.project_client_required");

        if (update.ContractValueAmount is not null && string.Equals(ContractValueSource, "contract", StringComparison.Ordinal))
            throw new DomainRuleViolation("core.project_contract_value_locked");

        if (update.ContractValueAmount is < 0)
            throw new DomainRuleViolation("core.project_contract_value_invalid");

        if (update.GrossFloorAreaM2 is < 0)
            throw new DomainRuleViolation("core.project_area_invalid");

        if (update.Latitude is < -90 or > 90 || update.Longitude is < -180 or > 180)
            throw new DomainRuleViolation("core.project_coordinates_invalid");

        NameAr = nameAr;
        if (update.NameEn is not null) NameEn = NullIfBlank(update.NameEn);
        if (update.ClientPartyId is not null) ClientPartyId = update.ClientPartyId;
        if (update.ConsultantPartyId is not null) ConsultantPartyId = update.ConsultantPartyId;
        if (update.ContractType is not null) ContractType = update.ContractType;
        if (update.ContractValueAmount is not null)
        {
            ContractValueAmount = update.ContractValueAmount;
            ContractValueSource ??= "wizard";
        }
        if (update.ContractValueIncludesVat is not null) ContractValueIncludesVat = update.ContractValueIncludesVat.Value;
        if (update.VatTaxCodeId is not null) VatTaxCodeId = update.VatTaxCodeId;
        if (update.Address is not null) Address = NullIfBlank(update.Address);
        if (update.City is not null) City = NullIfBlank(update.City);
        if (update.Governorate is not null) Governorate = NullIfBlank(update.Governorate);
        if (update.Latitude is not null) Latitude = update.Latitude;
        if (update.Longitude is not null) Longitude = update.Longitude;
        if (update.GrossFloorAreaM2 is not null) GrossFloorAreaM2 = update.GrossFloorAreaM2;
        if (!string.IsNullOrWhiteSpace(update.SiteTimezone)) SiteTimezone = update.SiteTimezone.Trim();
        if (update.SiteRolesSeeCosts is not null) SiteRolesSeeCosts = update.SiteRolesSeeCosts.Value;
        PlannedStartDate = start;
        PlannedEndDate = end;
    }

    /// <summary>Moves the setup wizard pointer (Spec 02 §4.2.1 current_setup_step).</summary>
    public void SetCurrentSetupStep(string stepKey)
    {
        if (!SetupSteps.All.Contains(stepKey))
            throw new DomainRuleViolation("core.setup_step_invalid");
        CurrentSetupStep = stepKey;
    }

    /// <summary>Remembers the last trade template that was applied to the project.</summary>
    public void RecordAppliedTemplate(Guid templateId)
    {
        if (templateId == Guid.Empty)
            throw new ArgumentException("Template id cannot be empty.", nameof(templateId));
        TradeTemplateId = templateId;
    }

    /// <summary>Marks contract value as authoritative from Contracts (BR-COR-12), locking it from Core edits.</summary>
    public void LockContractValueFromContract()
    {
        if (Status is ProjectStatus.Closed or ProjectStatus.Cancelled)
            throw new DomainRuleViolation("core.project_closed");
        ContractValueSource = "contract";
    }

    /// <summary>Marks an activation that went live with open blockers (BR-COR-15). The reason is mandatory (>= 10 chars, BR-COR-16).</summary>
    public void RecordGoLiveOverride(string reason, Guid by)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 10)
            throw new DomainRuleViolation("core.activation_override_reason_required");
        GoLiveOverrideReason = reason.Trim();
        GoLiveOverrideBy = by;
    }

    /// <summary>draft -> setup (start-setup). Needs a client and planned dates (BR-COR-11).</summary>
    public void StartSetup()
    {
        EnsureTransition(ProjectStatus.Setup, ProjectStatus.Draft);
        EnsureClientAndDatesPresent();
        Status = ProjectStatus.Setup;
    }

    /// <summary>
    /// setup -> active (activate). The actual start date is a date in the site timezone,
    /// computed by the caller. Readiness checks are evaluated by the application layer.
    /// </summary>
    public void Activate(DateOnly actualStartDate, DateTimeOffset now)
    {
        EnsureTransition(ProjectStatus.Active, ProjectStatus.Setup);
        EnsureClientAndDatesPresent();
        Status = ProjectStatus.Active;
        ActualStartDate = actualStartDate;
        ActivatedAt = now;
    }

    /// <summary>active -> on_hold (hold). A reason is required.</summary>
    public void Hold(string reason)
    {
        EnsureTransition(ProjectStatus.OnHold, ProjectStatus.Active);

        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("core.project_reason_required");

        Status = ProjectStatus.OnHold;
        HoldReason = reason.Trim();
    }

    /// <summary>on_hold -> active (resume).</summary>
    public void Resume()
    {
        EnsureTransition(ProjectStatus.Active, ProjectStatus.OnHold);
        Status = ProjectStatus.Active;
        HoldReason = null;
    }

    /// <summary>active -> closing (begin-closing).</summary>
    public void BeginClosing()
    {
        EnsureTransition(ProjectStatus.Closing, ProjectStatus.Active);
        Status = ProjectStatus.Closing;
    }


    /// <summary>
    /// closing -> closed (close). The close permission and the close-blocker providers are checked
    /// by the application layer. The reason is optional (e.g. an override reason, BR-COR-17).
    /// </summary>
    public void Close(DateOnly actualEndDate, DateTimeOffset now, string? reason = null)
    {
        EnsureTransition(ProjectStatus.Closed, ProjectStatus.Closing);
        Status = ProjectStatus.Closed;
        ActualEndDate = actualEndDate;
        ClosedAt = now;
        CloseReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    /// <summary>closed -> closing (reopen). A reason is required; the application layer audits it.</summary>
    public void Reopen(string reason)
    {
        EnsureTransition(ProjectStatus.Closing, ProjectStatus.Closed);

        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("core.project_reason_required");

        Status = ProjectStatus.Closing;
        ActualEndDate = null;
        ClosedAt = null;
        CloseReason = null;
    }


    /// <summary>draft or setup -> cancelled (cancel). "No usage" is checked by the application layer.</summary>
    public void Cancel()
    {
        EnsureTransition(ProjectStatus.Cancelled, ProjectStatus.Draft, ProjectStatus.Setup);
        Status = ProjectStatus.Cancelled;
    }

    /// <summary>
    /// Points the project at a different client party. Used when a party is merged into another one,
    /// so historical projects follow the surviving record instead of dangling on a merged party.
    /// </summary>
    public void ReassignClient(Guid clientPartyId)
    {
        if (clientPartyId == Guid.Empty) throw new DomainRuleViolation("core.project_client_required");
        if (Status is ProjectStatus.Closed or ProjectStatus.Cancelled)
            throw new DomainRuleViolation("core.project_not_mutable");
        ClientPartyId = clientPartyId;
    }

    private static Project Build(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        ProjectType projectType,
        string contractCurrency,
        string? nameEn,
        Guid? clientPartyId,
        DateOnly? plannedStartDate,
        DateOnly? plannedEndDate,
        ProjectStatus status,
        ProjectOriginType originType,
        Guid? originId)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("ProjectId cannot be empty.", nameof(id));

        tenantId.EnsureValid();

        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Project code is required.", nameof(code));

        if (string.IsNullOrWhiteSpace(nameAr))
            throw new DomainRuleViolation("core.project_name_required");

        if (string.IsNullOrWhiteSpace(contractCurrency))
            throw new DomainRuleViolation("core.currency_unknown");

        // planned_end_date >= planned_start_date when both are present (Spec 02 §4.2.1, BR-COR-11).
        if (plannedStartDate is not null && plannedEndDate is not null && plannedEndDate < plannedStartDate)
            throw new DomainRuleViolation("core.project_dates_invalid");

        return new Project
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim(),
            NameAr = nameAr.Trim(),
            NameEn = string.IsNullOrWhiteSpace(nameEn) ? null : nameEn.Trim(),
            ProjectType = projectType,
            Status = status,
            ContractCurrency = contractCurrency.Trim(),
            ClientPartyId = clientPartyId,
            PlannedStartDate = plannedStartDate,
            PlannedEndDate = plannedEndDate,
            OriginType = originType,
            OriginId = originId
        };
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // The action must start from one of the allowed statuses AND be a legal transition (Spec 02 §5.1).
    private void EnsureTransition(ProjectStatus to, params ProjectStatus[] allowedFrom)
    {
        if (!allowedFrom.Contains(Status) || !ProjectTransitions.CanTransition(Status, to))
            throw new DomainRuleViolation("core.project_invalid_transition");
    }

    // BR-COR-11: leaving draft / activating needs a client and planned dates.
    private void EnsureClientAndDatesPresent()
    {
        if (ClientPartyId is null)
            throw new DomainRuleViolation("core.project_client_required");

        if (PlannedStartDate is null || PlannedEndDate is null)
            throw new DomainRuleViolation("core.project_dates_invalid");
    }
}


