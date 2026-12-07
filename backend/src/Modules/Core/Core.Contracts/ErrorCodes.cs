namespace Construction.Core.Contracts;

public static class CoreErrorCodes
{
    // Party
    public const string PartyNotFound = "core.party_not_found";
    public const string PartyRequired = "core.party_required_fields";
    public const string PartyNameRequired = "core.party_name_required";
    public const string PartyTypeInvalid = "core.party_type_invalid";
    public const string PartyDuplicate = "core.party_duplicate";
    public const string PartyActionInvalid = "core.party_action_invalid";

    // Project
    public const string ProjectNotFound = "core.project_not_found";
    public const string ReadinessBlockersOpen = "core.readiness_blockers_open";
    public const string ProjectOverrideNotAllowed = "core.project_override_not_allowed";
    public const string ActivationOverrideReasonRequired = "core.activation_override_reason_required";
    public const string TemplateNotFound = "core.template_not_found";
    public const string TemplateInactive = "core.template_inactive";
    public const string TemplateZoneInvalid = "core.template_zone_invalid";
    public const string TemplateEmpty = "core.template_empty";
    public const string TemplateItemNoZone = "core.template_item_no_zone";
    public const string SeedNameUnknown = "core.seed_name_unknown";
    public const string ProjectNameRequired       = "core.project_name_required";
    public const string ProjectClosed             = "core.project_closed";
    public const string ProjectInvalidTransition  = "core.project_invalid_transition";
    public const string ProjectClientRequired     = "core.project_client_required";
    public const string ProjectDatesInvalid       = "core.project_dates_invalid";
    public const string ProjectReasonRequired     = "core.project_reason_required";
    public const string CurrencyUnknown           = "core.currency_unknown";
    public const string ProjectNotActive          = "core.project_not_active";
    public const string ProjectContractValueInvalid = "core.project_contract_value_invalid";
    public const string ProjectAreaInvalid        = "core.project_area_invalid";
    public const string ProjectCoordinatesInvalid = "core.project_coordinates_invalid";
    public const string ProjectContractTypeInvalid = "core.project_contract_type_invalid";
    public const string ProjectInUse              = "core.project_in_use";
    public const string ProjectCloseBlocked       = "core.project_close_blocked";
    public const string UsageCheckFailed          = "core.usage_check_failed";
    public const string ProjectTypeInvalid        = "core.project_type_invalid";
    public const string SetupStepInvalid          = "core.setup_step_invalid";

    // WorkPackage
    public const string WorkPackageNameRequired      = "core.work_package_name_required";
    public const string WorkPackageInvalidTransition = "core.work_package_invalid_transition";
    public const string WorkPackageReasonRequired    = "core.work_package_reason_required";
    public const string WorkPackageDuplicate         = "core.work_package_duplicate";
    public const string WorkPackageZoneInvalid       = "core.work_package_zone_invalid";
    public const string WorkPackageParentInvalid     = "core.work_package_parent_invalid";
    public const string WorkPackageUnitUnknown       = "core.work_package_unit_unknown";
    public const string WorkPackageInUse             = "core.work_package_in_use";
    public const string WorkPackageOpenItems         = "core.work_package_open_items";
    public const string WorkPackageNotOpen           = "core.work_package_not_open";
    public const string WorkPackageNoCostCodes       = "core.work_package_no_cost_codes";
    public const string CostCodeNotAllowedForWorkPackage = "core.cost_code_not_allowed_for_wp";
    public const string TradeNotFound                = "core.trade_not_found";
    public const string TradeDisabled                = "core.trade_disabled";
    public const string SetupStepNotSkippable        = "core.setup_step_not_skippable";
    public const string SetupStepBlocked             = "core.setup_step_blocked";
    public const string PartyScopeInvalid            = "core.party_scope_invalid";
    public const string ProgressMethodInvalid        = "core.progress_method_invalid";

    // Not found
    public const string WorkPackageNotFound  = "core.work_package_not_found";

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
    public const string ZoneFloorRangeInvalid = "core.zone_floor_range_invalid";

    // Unit
    public const string UnitNotFound                 = "core.unit_not_found";
    public const string UnitCodeRequired             = "core.unit_code_required";
    public const string UnitCodeDuplicate            = "core.unit_code_duplicate";
    public const string UnitNameRequired             = "core.unit_name_required";
    public const string UnitDimensionInvalid         = "core.unit_dimension_invalid";
    public const string UnitFactorInvalid            = "core.unit_factor_invalid";
    public const string UnitQuantityDecimalsInvalid  = "core.unit_quantity_decimals_invalid";
    public const string UnitSystemImmutable          = "core.unit_system_immutable";
    public const string UnitInUse                    = "core.unit_in_use";
    public const string UnitBaseUnitInvalid          = "core.unit_base_unit_invalid";
    public const string QuantityPrecisionExceeded    = "core.quantity_precision_exceeded";

    // Unit conversion
    public const string UnitConversionNotFound       = "core.unit_conversion_not_found";
    public const string UnitConversionDuplicate      = "core.unit_conversion_duplicate";
    public const string UnitConversionSameUnit       = "core.unit_conversion_same_unit";
    public const string UnitConversionKindInvalid    = "core.unit_conversion_kind_invalid";
    public const string UnitConversionUnavailable    = "core.unit_conversion_unavailable";

    // Cost code
    public const string CostCodeNotFound          = "core.cost_code_not_found";
    public const string CostCodeCodeRequired      = "core.cost_code_code_required";
    public const string CostCodeCodeDuplicate     = "core.cost_code_code_duplicate";
    public const string CostCodeNameRequired      = "core.cost_code_name_required";
    public const string CostCodeLevelInvalid      = "core.cost_code_level_invalid";
    public const string CostCodeCycle             = "core.cost_code_cycle";
    public const string CostCodeCategoryRequired  = "core.cost_code_category_required";
    public const string CostCodeCategoryInvalid   = "core.cost_code_category_invalid";
    public const string CostCodeHasActiveChildren = "core.cost_code_has_active_children";
    public const string CostCodeInactive          = "core.cost_code_inactive";
    public const string CostCodeInUse             = "core.cost_code_in_use";
    public const string CostCodeNotPostable       = "core.cost_code_not_postable";
    public const string CostCodeIsPostable        = "core.cost_code_is_postable";
}
