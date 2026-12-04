using System.Security.Cryptography;
using System.Text;
using Construction.Core.Core.Application.Ports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;

namespace Construction.Core.Infrastructure.Security;

/// <summary>
/// Real encryption for party secrets.
///
/// <para>
/// <see cref="Protect"/> uses the configured <see cref="IDataProtector"/>: authenticated encryption
/// with keys managed by the Data Protection key ring (persisted and rotated by the host). The purpose
/// string is fixed, so a payload protected for one purpose cannot be unprotected for another.
/// </para>
/// <para>
/// <see cref="Fingerprint"/> is HMAC-SHA256 under a dedicated key read from configuration. Data
/// Protection output is randomised per call and therefore unusable as a stable key, so the fingerprint
/// key is supplied explicitly. The constructor fails closed when it is missing rather than silently
/// falling back to an unkeyed hash.
/// </para>
/// </summary>
public sealed class DataProtectionSecretProtector : ISecretProtector
{
    private const string EncryptionPurpose = "Construction.Core.Parties.BankAccount.Iban.v1";
    public const string FingerprintKeyConfigurationPath = "Core:Parties:BankAccountFingerprintKey";

    private readonly IDataProtector _encryptor;
    private readonly byte[] _fingerprintKey;

    public DataProtectionSecretProtector(IDataProtectionProvider provider, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(configuration);

        _encryptor = provider.CreateProtector(EncryptionPurpose);

        var configuredKey = configuration[FingerprintKeyConfigurationPath];
        if (string.IsNullOrWhiteSpace(configuredKey) || configuredKey.Length < 32)
        {
            throw new InvalidOperationException(
                $"Configuration '{FingerprintKeyConfigurationPath}' must be set to a secret of at least 32 characters. " +
                "Bank account fingerprints cannot be computed without it, and falling back to an unkeyed hash would " +
                "let anyone with database access confirm a guessed account number.");
        }

        _fingerprintKey = Encoding.UTF8.GetBytes(configuredKey);
    }

    public string Protect(string plaintext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        return _encryptor.Protect(plaintext);
    }

    public string Unprotect(string protectedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedValue);
        return _encryptor.Unprotect(protectedValue);
    }

    public string Fingerprint(string plaintext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        using var hmac = new HMACSHA256(_fingerprintKey);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(plaintext))).ToLowerInvariant();
    }
}
