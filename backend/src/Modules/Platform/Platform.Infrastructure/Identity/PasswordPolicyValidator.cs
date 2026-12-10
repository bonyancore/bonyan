using System.Collections.Frozen;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Domain.Identity;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Enforces Spec 01 §6.1 BR-PLT-06 password policy:
/// <list type="bullet">
///   <item>Minimum length counted in Unicode scalar values (<see cref="string.EnumerateRunes()"/>) so supplementary-plane characters (e.g. emojis) cannot inflate UTF-16 <c>Length</c>.</item>
///   <item>Must not equal the user's email, Arabic full name, or English full name (trimmed, case-insensitive).</item>
///   <item>Must not appear in the offline HIBP Pwned Passwords top-10,000 SHA-1 breached-password set.</item>
/// </list>
/// SHA-1 is used exclusively for matching against the offline HIBP SHA-1 index; user password storage remains Argon2id (<see cref="Argon2idPasswordHasher"/>).
/// </summary>
public sealed class PasswordPolicyValidator : IPasswordPolicyValidator
{
    private const string EmbeddedResourceName =
        "Construction.Platform.Infrastructure.Identity.Data.hibp-top-10000-sha1.txt";

    private static readonly Lazy<FrozenSet<string>> EmbeddedBreachedHashes =
        new(LoadEmbeddedBlocklist, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly IdentityOptions _options;
    private readonly FrozenSet<string> _breachedHashes;

    public PasswordPolicyValidator(IOptions<IdentityOptions>? options = null)
        : this(options, EmbeddedBreachedHashes.Value)
    {
    }

    /// <summary>
    /// Deterministic constructor for unit testing with synthetic SHA-1 hash sets.
    /// </summary>
    public PasswordPolicyValidator(
        IOptions<IdentityOptions>? options,
        IReadOnlySet<string> breachedSha1Hashes)
    {
        ArgumentNullException.ThrowIfNull(breachedSha1Hashes);
        _options = options?.Value ?? new IdentityOptions();
        if (_options.PasswordMinLength < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "Identity:PasswordMinLength must be at least 1.");
        }

        _breachedHashes = breachedSha1Hashes is FrozenSet<string> frozen && frozen.Comparer.Equals(StringComparer.Ordinal)
            ? frozen
            : breachedSha1Hashes.ToFrozenSet(StringComparer.Ordinal);
    }

    public IReadOnlySet<string> BreachedHashes => _breachedHashes;

    public Result Validate(
        string password,
        string? email = null,
        string? fullNameAr = null,
        string? fullNameEn = null)
    {
        if (string.IsNullOrEmpty(password))
        {
            return Result.Failure(
                Error.Validation(
                    PlatformErrorCodes.PasswordPolicy,
                    $"Password must be at least {_options.PasswordMinLength} characters."));
        }

        // Count Unicode scalar values (runes) rather than UTF-16 code units.
        var runeCount = password.EnumerateRunes().Count();
        if (runeCount < _options.PasswordMinLength)
        {
            return Result.Failure(
                Error.Validation(
                    PlatformErrorCodes.PasswordPolicy,
                    $"Password must be at least {_options.PasswordMinLength} characters."));
        }

        var trimmedPassword = password.Trim();
        if (MatchesIdentityField(trimmedPassword, email)
            || MatchesIdentityField(trimmedPassword, fullNameAr)
            || MatchesIdentityField(trimmedPassword, fullNameEn))
        {
            return Result.Failure(
                Error.Validation(
                    PlatformErrorCodes.PasswordPolicy,
                    "Password must not match your email or name."));
        }

        var sha1Hex = ComputeSha1UpperHex(password);
        if (_breachedHashes.Contains(sha1Hex))
        {
            return Result.Failure(
                Error.Validation(
                    PlatformErrorCodes.PasswordPolicy,
                    "Password appears in the breached-password list and cannot be used."));
        }

        return Result.Success();
    }

    public static string ComputeSha1UpperHex(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
#pragma warning disable CA5350 // SHA-1 is used exclusively for offline HIBP breached-password index lookup; user passwords are stored with Argon2id.
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(password));
#pragma warning restore CA5350
        return Convert.ToHexString(hash);
    }

    private static bool MatchesIdentityField(string trimmedPassword, string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        return string.Equals(trimmedPassword, candidate.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static FrozenSet<string> LoadEmbeddedBlocklist()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded HIBP breached-password resource '{EmbeddedResourceName}' was not found.");

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var set = new HashSet<string>(10_000, StringComparer.Ordinal);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed.Length != 40 || !IsUpperHex(trimmed))
            {
                throw new InvalidOperationException(
                    "Embedded HIBP breached-password resource contains an invalid SHA-1 hash entry.");
            }

            set.Add(trimmed);
        }

        if (set.Count == 0)
        {
            throw new InvalidOperationException(
                "Embedded HIBP breached-password resource is empty.");
        }

        return set.ToFrozenSet(StringComparer.Ordinal);
    }

    private static bool IsUpperHex(string value)
    {
        foreach (var ch in value)
        {
            if (!((ch >= '0' && ch <= '9') || (ch >= 'A' && ch <= 'F')))
            {
                return false;
            }
        }

        return true;
    }
}
