using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;

namespace Construction.Platform.Infrastructure.Operators;

public sealed class OperatorMfaOptions
{
    public const string SectionName = "Identity";

    // Strictly for local Development/test environments when Identity:MfaEncryptionKey is omitted.
    // Never permitted outside Development.
    public const string DevelopmentDefaultMfaKey = "BonyanDevOnlyMfaAes256GcmKey32Bytes!";

    public string MfaEncryptionKey { get; set; } = string.Empty;

    public byte[] ResolveAes256Key(IHostEnvironment? environment)
    {
        var raw = MfaEncryptionKey;
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (environment is null || !environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "Identity:MfaEncryptionKey must be configured in non-Development environments.");
            }

            raw = DevelopmentDefaultMfaKey;
        }

        // Derive a deterministic 32-byte AES-256 key from configured secret material.
        return SHA256.HashData(Encoding.UTF8.GetBytes(raw));
    }
}

public sealed class OperatorBootstrapOptions
{
    public const string SectionName = "OperatorBootstrap";

    public string Email { get; set; } = string.Empty;
    public string InitialPassword { get; set; } = string.Empty;
    public string FullNameAr { get; set; } = "مدير النظام";
    public string FullNameEn { get; set; } = "Super Admin";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrWhiteSpace(InitialPassword);
}
