using System.Security.Cryptography;
using System.Text;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Identity;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Identity;

public sealed class PasswordPolicyValidatorTests
{
    private readonly PasswordPolicyValidator _validator = new(Options.Create(new IdentityOptions()));

    [Fact]
    public void Validate_NineAsciiCharacters_RejectedWithPasswordPolicyError()
    {
        var result = _validator.Validate("Abcdefg1!");

        Assert.True(result.IsFailure);
        Assert.Equal(PlatformErrorCodes.PasswordPolicy, result.Error.Code);
    }

    [Fact]
    public void Validate_TenAsciiCharactersNotBreached_Accepted()
    {
        var result = _validator.Validate("Bny!9qZx2#");

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Validate_ArabicUnicodeCharacters_CountedByRunes()
    {
        // 9 Arabic characters -> rejected
        var nineArabic = _validator.Validate("كلمةمرور١");
        Assert.True(nineArabic.IsFailure);
        Assert.Equal(PlatformErrorCodes.PasswordPolicy, nineArabic.Error.Code);

        // 10 Arabic characters -> accepted (not breached, not matching identity)
        var tenArabic = _validator.Validate("كلمةمرور١٢");
        Assert.True(tenArabic.IsSuccess);
    }

    [Fact]
    public void Validate_FiveSupplementaryPlaneEmojis_RejectedDespiteTenUtf16CodeUnits()
    {
        // 5 supplementary-plane emojis = 10 UTF-16 code units, but only 5 Unicode scalar values (runes)
        var fiveEmojis = "🔐🔑🚀🎉🔥";
        Assert.Equal(10, fiveEmojis.Length);
        Assert.Equal(5, fiveEmojis.EnumerateRunes().Count());

        var result = _validator.Validate(fiveEmojis);

        Assert.True(result.IsFailure);
        Assert.Equal(PlatformErrorCodes.PasswordPolicy, result.Error.Code);
    }

    [Fact]
    public void Validate_ConfigurableMinimumLength_IsRespected()
    {
        var customValidator = new PasswordPolicyValidator(
            Options.Create(new IdentityOptions { PasswordMinLength = 12 }));

        Assert.True(customValidator.Validate("Bny!9qZx2#K").IsFailure);
        Assert.True(customValidator.Validate("Bny!9qZx2#Kp").IsSuccess);
    }

    [Fact]
    public void Validate_MatchesEmail_CaseInsensitiveAndTrimmed_Rejected()
    {
        var result = _validator.Validate(
            "  Admin@Bonyan.Example  ",
            email: "admin@bonyan.example");

        Assert.True(result.IsFailure);
        Assert.Equal(PlatformErrorCodes.PasswordPolicy, result.Error.Code);
    }

    [Fact]
    public void Validate_MatchesArabicOrEnglishFullName_CaseInsensitiveAndTrimmed_Rejected()
    {
        var arabicMatch = _validator.Validate(
            "  أحمد محمد علي  ",
            fullNameAr: "أحمد محمد علي",
            fullNameEn: "Ahmed Mohamed Ali");
        Assert.True(arabicMatch.IsFailure);
        Assert.Equal(PlatformErrorCodes.PasswordPolicy, arabicMatch.Error.Code);

        var englishMatch = _validator.Validate(
            "  ahmed mohamed ali ",
            fullNameAr: "أحمد محمد علي",
            fullNameEn: "Ahmed Mohamed Ali");
        Assert.True(englishMatch.IsFailure);
        Assert.Equal(PlatformErrorCodes.PasswordPolicy, englishMatch.Error.Code);
    }

    [Theory]
    [InlineData("1234567890")]
    [InlineData("password123")]
    public void Validate_KnownBreachedTenPlusCharPasswordInHibpTop10k_Rejected(string breachedPassword)
    {
        var sha1 = PasswordPolicyValidator.ComputeSha1UpperHex(breachedPassword);
        Assert.Contains(sha1, _validator.BreachedHashes);

        var result = _validator.Validate(breachedPassword);

        Assert.True(result.IsFailure);
        Assert.Equal(PlatformErrorCodes.PasswordPolicy, result.Error.Code);
    }

    [Fact]
    public void EmbeddedDataset_ContainsKnownTopBreachedHashes_123456AndPassword()
    {
        var sha1_123456 = PasswordPolicyValidator.ComputeSha1UpperHex("123456");
        var sha1_password = PasswordPolicyValidator.ComputeSha1UpperHex("password");

        Assert.Contains(sha1_123456, _validator.BreachedHashes);
        Assert.Contains(sha1_password, _validator.BreachedHashes);
    }

    [Fact]
    public void Validate_HighEntropyNonBreachedPassword_Accepted()
    {
        const string strong = "Bonyan-Unique-Test-9x!4mQ2#vL8";
        Assert.DoesNotContain(PasswordPolicyValidator.ComputeSha1UpperHex(strong), _validator.BreachedHashes);

        var result = _validator.Validate(
            strong,
            email: "engineer@bonyan.example",
            fullNameAr: "مهندس الموقع",
            fullNameEn: "Site Engineer");

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Validate_SyntheticSetLookup_IsOrdinalAndCaseSensitive()
    {
        const string lower = "breached-case-test-123";
        const string mixed = "Breached-Case-Test-123";
        var lowerSha1 = PasswordPolicyValidator.ComputeSha1UpperHex(lower);

        var synthetic = new PasswordPolicyValidator(
            Options.Create(new IdentityOptions()),
            new HashSet<string>(StringComparer.Ordinal) { lowerSha1 });

        // Exact case matches synthetic set -> rejected
        Assert.True(synthetic.Validate(lower).IsFailure);
        // Different casing has a different SHA-1 digest -> accepted
        Assert.True(synthetic.Validate(mixed).IsSuccess);
        // Lowercase hex in synthetic set does not match ComputeSha1UpperHex ordinal lookup
        var lowercaseHexValidator = new PasswordPolicyValidator(
            Options.Create(new IdentityOptions()),
            new HashSet<string>(StringComparer.Ordinal) { lowerSha1.ToLowerInvariant() });
        Assert.True(lowercaseHexValidator.Validate(lower).IsSuccess);
    }

    [Fact]
    public void Validate_MultiByteUtf8ArabicPassword_HashesAndMatchesDeterministically()
    {
        const string arabicBreached = "كلمة-مرور-تجريبية-123";
        const string arabicSafe = "كلمة-مرور-آمنة-مختلفة-987";

#pragma warning disable CA5350 // SHA-1 is used exclusively to verify HIBP breached-password index matching.
        var expectedSha1 = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(arabicBreached)));
#pragma warning restore CA5350
        var synthetic = new PasswordPolicyValidator(
            Options.Create(new IdentityOptions()),
            new HashSet<string>(StringComparer.Ordinal) { expectedSha1 });

        Assert.True(synthetic.Validate(arabicBreached).IsFailure);
        Assert.True(synthetic.Validate(arabicSafe).IsSuccess);
    }

    [Fact]
    public void EmbeddedDataset_Integrity_Exactly10000UniqueUppercaseSha1Hashes()
    {
        Assert.Equal(10_000, _validator.BreachedHashes.Count);
        Assert.All(_validator.BreachedHashes, hash =>
        {
            Assert.Equal(40, hash.Length);
            Assert.All(hash, c => Assert.True((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F')));
        });
    }
}
