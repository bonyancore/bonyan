namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Closed legacy alias map for non-conflicting historical Platform endpoints (Plan §7.2).
/// A null target indicates authentication-only resolution (no permission required).
/// Unlisted legacy strings (such as platform.approval.request and platform.file.delete) fail closed.
/// </summary>
public static class PlatformPermissionAliases
{
    private static readonly Dictionary<string, string?> Map =
        new(StringComparer.Ordinal)
        {
            ["platform.file.link"] = "platform.file.upload",
            ["platform.notification.view"] = null,
            ["platform.notification.manage"] = "platform.notification.manage_templates"
        };

    public static bool TryResolve(string policyName, out string? targetPermission) =>
        Map.TryGetValue(policyName, out targetPermission);
}
