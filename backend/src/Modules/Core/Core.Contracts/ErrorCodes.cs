namespace Construction.Core.Contracts;

public static class CoreErrorCodes
{
    // Project
    public const string ProjectNotFound = "core.project_not_found";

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
