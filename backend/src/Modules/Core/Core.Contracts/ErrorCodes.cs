namespace Construction.Core.Contracts;

public static class CoreErrorCodes
{
    // Party
    public const string PartyNotFound = "core.party_not_found";
    public const string PartyRequired = "core.party_required_fields";
    public const string PartyNameRequired = "core.party_name_required";
    public const string PartyTypeInvalid = "core.party_type_invalid";
    public const string PartyMergeInvalid = "core.party_merge_invalid";
    public const string PartyDuplicateWarning = "core.party_duplicate_warning";
    public const string PartyActionInvalid = "core.party_action_invalid";
    public const string MergeLogNotFound = "core.merge_log_not_found";
    public const string MergeUndoExpired = "core.merge_undo_expired";
    public const string MergeUndoUnavailable = "core.merge_undo_unavailable";

    // Project
    public const string ProjectNotFound = "core.project_not_found";
    public const string ReadinessBlockersOpen = "core.readiness_blockers_open";
    public const string ReadinessProviderUnavailable = "core.readiness_provider_unavailable";
    public const string ProjectOverrideNotAllowed = "core.project_override_not_allowed";
    public const string ActivationOverrideReasonRequired = "core.activation_override_reason_required";
    public const string TemplateNotFound = "core.template_not_found";
    public const string TemplateInactive = "core.template_inactive";
    public const string TemplateInUse = "core.template_in_use";
    public const string TemplateZoneInvalid = "core.template_zone_invalid";
    public const string TemplateEmpty = "core.template_empty";
    public const string TemplateItemNoZone = "core.template_item_no_zone";
    public const string TemplateCodeRequired = "core.template_code_required";
    public const string TemplateCodeDuplicate = "core.template_code_duplicate";
    public const string TemplateNameRequired = "core.template_name_required";
    public const string TemplateItemInvalid = "core.template_item_invalid";
    public const string TemplateItemTradeUnknown = "core.template_item_trade_unknown";
    public const string TemplateItemInUse = "core.template_item_in_use";
    public const string SeedNameUnknown = "core.seed_name_unknown";
    public const string ProjectNameRequired = "core.project_name_required";
    public const string ProjectClosed = "core.project_closed";
    public const string ProjectInvalidTransition = "core.project_invalid_transition";
    public const string ProjectClientRequired = "core.project_client_required";
    public const string ProjectDatesInvalid = "core.project_dates_invalid";
    public const string ProjectReasonRequired = "core.project_reason_required";
    public const string CurrencyUnknown = "core.currency_unknown";
    public const string CurrencyNotEnabled = "core.currency_not_enabled";
    public const string ProjectNotActive = "core.project_not_active";
    public const string ProjectContractValueInvalid = "core.project_contract_value_invalid";
    public const string ProjectContractValueLocked = "core.project_contract_value_locked";
    public const string ProjectAreaInvalid = "core.project_area_invalid";
    public const string ProjectCoordinatesInvalid = "core.project_coordinates_invalid";
    public const string ProjectContractTypeInvalid = "core.project_contract_type_invalid";
    public const string ProjectInUse = "core.project_in_use";
    public const string ProjectCloseBlocked = "core.project_close_blocked";
    public const string UsageCheckFailed = "core.usage_check_failed";
    public const string ProjectTypeInvalid = "core.project_type_invalid";
    public const string SetupStepInvalid = "core.setup_step_invalid";

    // WorkPackage
    public const string WorkPackageNameRequired = "core.work_package_name_required";
    public const string WorkPackageInvalidTransition = "core.work_package_invalid_transition";
    public const string WorkPackageReasonRequired = "core.work_package_reason_required";
    public const string WorkPackageDuplicate = "core.work_package_duplicate";
    public const string WorkPackageZoneInvalid = "core.work_package_zone_invalid";
    public const string WorkPackageParentInvalid = "core.work_package_parent_invalid";
    public const string WorkPackageUnitUnknown = "core.work_package_unit_unknown";
    public const string WorkPackageInUse = "core.work_package_in_use";
    public const string WorkPackageOpenItems = "core.work_package_open_items";
    public const string WorkPackageNotOpen = "core.work_package_not_open";
    public const string WorkPackageNoCostCodes = "core.work_package_no_cost_codes";
    public const string CostCodeNotAllowedForWorkPackage = "core.cost_code_not_allowed_for_wp";
    public const string TradeNotFound = "core.trade_not_found";
    public const string TradeDisabled = "core.trade_disabled";
    public const string TradeCodeRequired = "core.trade_code_required";
    public const string TradeCodeDuplicate = "core.trade_code_duplicate";
    public const string TradeNameRequired = "core.trade_name_required";
    public const string TradeUnitRequired = "core.trade_unit_required";
    public const string TradeUnitUnknown = "core.trade_unit_unknown";
    public const string SetupStepNotSkippable = "core.setup_step_not_skippable";
    public const string SetupStepBlocked = "core.setup_step_blocked";
    public const string PartyScopeInvalid = "core.party_scope_invalid";
    public const string ProgressMethodInvalid = "core.progress_method_invalid";
    public const string ProgressMethodLocked = "core.progress_method_locked";
    public const string TradeSortOrderInvalid = "core.trade_sort_order_invalid";
    public const string TradeInUse = "core.trade_in_use";

    // Not found
    public const string WorkPackageNotFound = "core.work_package_not_found";

    // Zone
    public const string ZoneNotFound = "core.zone_not_found";
    public const string ZoneCodeRequired = "core.zone_code_required";
    public const string ZoneCodeDuplicate = "core.zone_code_duplicate";
    public const string ZoneNameRequired = "core.zone_name_required";
    public const string ZoneTypeInvalid = "core.zone_type_invalid";
    public const string ZoneDepthExceeded = "core.zone_depth_exceeded";
    public const string ZoneCycle = "core.zone_cycle";
    public const string ZoneHasActiveChildren = "core.zone_has_active_children";
    public const string ZoneInUse = "core.zone_in_use";
    public const string ZoneInactive = "core.zone_inactive";
    public const string ZoneParentInvalid = "core.zone_parent_invalid";
    public const string ZoneFloorRangeInvalid = "core.zone_floor_range_invalid";

    // Unit
    public const string UnitNotFound = "core.unit_not_found";
    public const string UnitCodeRequired = "core.unit_code_required";
    public const string UnitCodeDuplicate = "core.unit_code_duplicate";
    public const string UnitNameRequired = "core.unit_name_required";
    public const string UnitDimensionInvalid = "core.unit_dimension_invalid";
    public const string UnitFactorInvalid = "core.unit_factor_invalid";
    public const string UnitQuantityDecimalsInvalid = "core.unit_quantity_decimals_invalid";
    public const string UnitSystemImmutable = "core.unit_system_immutable";
    public const string UnitInUse = "core.unit_in_use";
    public const string UnitBaseUnitInvalid = "core.unit_base_unit_invalid";
    public const string QuantityPrecisionExceeded = "core.quantity_precision_exceeded";

    // Unit conversion
    public const string UnitConversionNotFound = "core.unit_conversion_not_found";
    public const string UnitConversionDuplicate = "core.unit_conversion_duplicate";
    public const string UnitConversionSameUnit = "core.unit_conversion_same_unit";
    public const string UnitConversionKindInvalid = "core.unit_conversion_kind_invalid";
    public const string UnitConversionUnavailable = "core.unit_conversion_unavailable";

    // Cost code
    public const string CostCodeNotFound = "core.cost_code_not_found";
    public const string CostCodeCodeRequired = "core.cost_code_code_required";
    public const string CostCodeCodeDuplicate = "core.cost_code_duplicate";
    public const string CostCodeNameRequired = "core.cost_code_name_required";
    public const string CostCodeLevelInvalid = "core.cost_code_level_invalid";
    public const string CostCodeCycle = "core.cost_code_cycle";
    public const string CostCodeCategoryRequired = "core.cost_code_category_required";
    public const string CostCodeCategoryInvalid = "core.cost_code_category_invalid";
    public const string CostCodeHasActiveChildren = "core.cost_code_has_active_children";
    public const string CostCodeInactive = "core.cost_code_inactive";
    public const string CostCodeInUse = "core.cost_code_in_use";
    public const string CostCodeNotPostable = "core.cost_code_not_postable";
    public const string CostCodeIsPostable = "core.cost_code_is_postable";

    // Material
    public const string MaterialNotFound = "core.material_not_found";
    public const string MaterialInactive = "core.material_inactive";
    public const string MaterialNameRequired = "core.material_name_required";
    public const string MaterialValidityInvalid = "core.material_validity_invalid";
    public const string MaterialInvalidTransition = "core.material_invalid_transition";
    public const string MaterialCodeDuplicate = "core.material_code_duplicate";
    public const string MaterialSpecsInvalid = "core.material_spec_invalid";
    public const string MaterialAliasInvalid = "core.material_alias_invalid";
    public const string MaterialMergeInvalid = "core.material_merge_invalid";
    public const string MaterialMergeNotFound = "core.merge_log_not_found";
    public const string MaterialMergeUndoExpired = "core.merge_undo_expired";
    public const string MaterialMergeUndoUnavailable = "core.merge_undo_unavailable";
    public const string MaterialAlternativeInvalid = "core.material_alternative_invalid";
    public const string MaterialAlternativeNotFound = "core.material_alternative_not_found";
    public const string MaterialDuplicateWarning = "core.material_duplicate_warning";
    public const string MaterialMatchTextRequired = "core.material_match_text_required";
    public const string AliasConflict = "core.alias_conflict";
    public const string AliasNotFound = "core.alias_not_found";
    public const string MaterialCategoryNotFound = "core.material_category_not_found";
    public const string MaterialCategoryInactive = "core.material_category_inactive";
    public const string MaterialCategoryCodeDuplicate = "core.material_category_code_duplicate";
    public const string MaterialCategoryInvalid = "core.material_category_invalid";
    public const string MaterialAttributeNotFound = "core.material_attribute_not_found";
    public const string MaterialAttributeDuplicate = "core.material_attribute_duplicate";
    public const string MaterialAttributeInvalid = "core.material_attribute_invalid";

    // COR-E1: Company settings, currencies, tax codes, fiscal calendar, exchange rates, holidays
    public const string BaseCurrencyLocked = "core.base_currency_locked";
    public const string BaseCurrencyCannotDisable = "core.base_currency_cannot_disable";
    public const string FiscalStartInvalid = "core.fiscal_start_invalid";
    public const string TaxCodeDuplicate = "core.tax_code_duplicate";
    public const string TaxCodeNotFound = "core.tax_code_not_found";
    public const string TaxRateOverlap = "core.tax_rate_overlap";
    public const string TaxRateMissing = "core.tax_rate_missing";
    public const string TaxCodeInUse = "core.tax_code_in_use";
    public const string DefaultVatTaxCodeInvalid = "core.default_vat_tax_code_invalid";
    public const string FiscalYearNotFound = "core.fiscal_year_not_found";
    public const string FiscalYearGap = "core.fiscal_year_gap";
    public const string FiscalYearOverlap = "core.fiscal_year_overlap";
    public const string FiscalPeriodMissing = "core.fiscal_period_missing";
    public const string FiscalYearInUse = "core.fiscal_year_in_use";
    public const string FxRateInvalid = "core.fx_rate_invalid";
    public const string FxRateMissing = "core.fx_rate_missing";
    public const string FxRateStale = "core.fx_rate_stale";
    public const string FxRateNotFound = "core.fx_rate_not_found";
    public const string HolidayDuplicate = "core.holiday_duplicate";
    public const string HolidayNotFound = "core.holiday_not_found";
}
