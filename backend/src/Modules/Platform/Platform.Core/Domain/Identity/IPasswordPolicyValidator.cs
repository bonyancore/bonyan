using Construction.Kernel;

namespace Construction.Platform.Core.Domain.Identity;

/// <summary>
/// Validates plaintext passwords against Spec 01 §6.1 BR-PLT-06:
/// minimum Unicode scalar-value length, non-equality to user identity fields,
/// and exclusion from the offline top-10,000 breached-password SHA-1 blocklist.
/// </summary>
public interface IPasswordPolicyValidator
{
    Result Validate(
        string password,
        string? email = null,
        string? fullNameAr = null,
        string? fullNameEn = null);
}

