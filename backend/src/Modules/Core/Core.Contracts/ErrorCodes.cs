namespace Construction.Core.Contracts;

public static class CoreErrorCodes
{
    // Project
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

