namespace Construction.Core.Contracts;

public static class CoreErrorCodes
{
    // Project
    public const string ProjectNotFound = "core.project_not_found";
    public const string ProjectNameRequired       = "core.project_name_required";
    public const string ProjectClosed             = "core.project_closed";
    public const string ProjectInvalidTransition  = "core.project_invalid_transition";
    public const string ProjectClientRequired     = "core.project_client_required";
    public const string ProjectDatesInvalid       = "core.project_dates_invalid";
    public const string ProjectReasonRequired     = "core.project_reason_required";
    public const string CurrencyUnknown           = "core.currency_unknown";

    // WorkPackage
    public const string WorkPackageNameRequired      = "core.work_package_name_required";
    public const string WorkPackageInvalidTransition = "core.work_package_invalid_transition";
    public const string WorkPackageReasonRequired    = "core.work_package_reason_required";

    // Not found
    public const string ProjectNotFound      = "core.project_not_found";
    public const string WorkPackageNotFound  = "core.work_package_not_found";
}

    // Zone
    public const string ZoneNotFound          = "core.zone_not_found";
    public const string ZoneCodeRequired      = "core.zone_code_required";
    public const string ZoneCodeDuplicate     = "core.zone_code_duplicate";
    public const string ZoneNameRequired      = "core.zone_name_required";
    public const string ZoneTypeInvalid       = "core.zone_type_invalid";
    public const string ZoneDepthExceeded     = "core.zone_depth_exceeded";
    public const string ZoneCycle             = "core.zone_cycle";
    public const string ZoneHasActiveChildren = "core.zone_has_active_children";
    public const string ZoneInUse             = "core.zone_in_use";
    public const string ZoneParentInvalid     = "core.zone_parent_invalid";
}
