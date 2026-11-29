using Microsoft.AspNetCore.Authorization;

namespace Construction.Platform.Infrastructure.Identity;

public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public PermissionRequirement(string permissionCode)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
        {
            throw new ArgumentException("Permission code cannot be empty.", nameof(permissionCode));
        }

        PermissionCode = permissionCode;
    }

    public string PermissionCode { get; }
}
