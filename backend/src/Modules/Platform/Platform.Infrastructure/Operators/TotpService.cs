using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Construction.Platform.Infrastructure.Operators;

/// <summary>
/// RFC 6238 TOTP (HMAC-SHA1, 6 digits, 30-second step) and AES-256-GCM secret encryption.
/// </summary>
public sealed class TotpService
{
    private const int SecretSizeBytes = 20; // 160 bits per RFC 4226 / 6238
    private const int StepSeconds = 30;
    private const int CodeDigits = 6;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static byte[] GenerateSecret()
    {
        return RandomNumberGenerator.GetBytes(SecretSizeBytes);
    }

    public static string ToBase32(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return string.Empty;
        }

        var output = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = data[0];
        int next = 1;
        int bitsLeft = 8;

        while (bitsLeft > 0 || next < data.Length)
        {
            if (bitsLeft < 5)
            {
                if (next < data.Length)
                {
                    buffer <<= 8;
                    buffer |= data[next++] & 0xFF;
                    bitsLeft += 8;
                }
                else
                {
                    int pad = 5 - bitsLeft;
                    buffer <<= pad;
                    bitsLeft += pad;
                }
            }

            int index = 0x1F & (buffer >> (bitsLeft - 5));
            bitsLeft -= 5;
            output.Append(Base32Alphabet[index]);
        }

        return output.ToString();
    }

    public static string BuildOtpAuthUri(string email, string secretBase32, string issuer = "Bonyan")
    {
        var label = Uri.EscapeDataString($"{issuer}:{email}");
        var escapedIssuer = Uri.EscapeDataString(issuer);
        return $"otpauth://totp/{label}?secret={secretBase32}&issuer={escapedIssuer}&algorithm=SHA1&digits={CodeDigits}&period={StepSeconds}";
    }

    public static byte[] EncryptSecret(ReadOnlySpan<byte> plaintextSecret, ReadOnlySpan<byte> aes256Key)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintextSecret.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(aes256Key, TagSize);
        aes.Encrypt(nonce, plaintextSecret, ciphertext, tag);

        var combined = new byte[NonceSize + TagSize + ciphertext.Length];
        nonce.CopyTo(combined, 0);
        tag.CopyTo(combined, NonceSize);
        ciphertext.CopyTo(combined, NonceSize + TagSize);
        return combined;
    }

    public static byte[] DecryptSecret(ReadOnlySpan<byte> encrypted, ReadOnlySpan<byte> aes256Key)
    {
        if (encrypted.Length < NonceSize + TagSize + 1)
        {
            throw new CryptographicException("Invalid encrypted MFA secret payload.");
        }

        var nonce = encrypted[..NonceSize];
        var tag = encrypted.Slice(NonceSize, TagSize);
        var ciphertext = encrypted[(NonceSize + TagSize)..];
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(aes256Key, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return plaintext;
    }

    public static bool TryVerifyCode(
        ReadOnlySpan<byte> secret,
        string code,
        DateTimeOffset utcNow,
        long? lastUsedStep,
        out long matchedStep)
    {
        matchedStep = 0;

        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var trimmed = code.Trim();
        if (trimmed.Length != CodeDigits || !trimmed.All(char.IsAsciiDigit))
        {
            return false;
        }

        var currentStep = utcNow.ToUnixTimeSeconds() / StepSeconds;
        for (long offset = -1; offset <= 1; offset++)
        {
            var candidateStep = currentStep + offset;
            if (lastUsedStep.HasValue && candidateStep <= lastUsedStep.Value)
            {
                continue;
            }

            var expected = ComputeTotp(secret, candidateStep);
            if (CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(trimmed),
                Encoding.ASCII.GetBytes(expected)))
            {
                matchedStep = candidateStep;
                return true;
            }
        }

        return false;
    }

    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "RFC 6238 TOTP specifies HMAC-SHA1 for standard authenticator compatibility.")]
    public static string ComputeTotp(ReadOnlySpan<byte> secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(secret, counter, hash);

        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24)
            | ((hash[offset + 1] & 0xFF) << 16)
            | ((hash[offset + 2] & 0xFF) << 8)
            | (hash[offset + 3] & 0xFF);

        int otp = binary % 1_000_000;
        return otp.ToString("D6", CultureInfo.InvariantCulture);
    }
}
