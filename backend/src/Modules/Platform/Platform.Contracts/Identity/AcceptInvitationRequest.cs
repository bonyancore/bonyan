namespace Construction.Platform.Contracts.Identity;

/// <summary>
/// Request payload for accepting a tenant-admin invitation (Spec 01 §7.2, PLT-111).
/// Carries the one-time token in the JSON body so it never appears in HTTP paths or access logs.
/// </summary>
public sealed record AcceptInvitationRequest(
    string Token,
    string Password,
    string? FullNameAr = null,
    string? FullNameEn = null,
    string? Phone = null);
