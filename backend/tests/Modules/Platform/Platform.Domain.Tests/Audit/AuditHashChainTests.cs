using System.Security.Cryptography;
using System.Text;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Infrastructure.Identity;
using Xunit;

namespace Construction.Platform.Domain.Tests.Audit;

public sealed class AuditHashChainTests
{
    private static readonly Guid SampleId = Guid.Parse("01960000-0000-7000-8000-000000000001");
    private static readonly Guid SampleTenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SampleUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset SampleAt = new(2026, 12, 1, 10, 20, 30, 123, TimeSpan.Zero);

    [Fact]
    public void CanonicalizeJson_NormalizesNumbersKeysArabicAndUnicodeEscapes()
    {
        var input1 = """{"b":1.0,"a":"مرحبا \u0628\u0627\u0644\u0639\u0627\u0644\u0645","c":-0.0,"d":1e2,"e":0.00100}""";
        var input2 = """{"e":1e-3,"d":100,"c":0,"b":1,"a":"مرحبا بالعالم"}""";

        var c1 = AuditHashChain.CanonicalizeJson(input1);
        var c2 = AuditHashChain.CanonicalizeJson(input2);

        Assert.Equal(c1, c2);
        Assert.Equal("""{"a":"مرحبا بالعالم","b":1,"c":0,"d":100,"e":0.001}""", c1);
    }

    [Fact]
    public void CanonicalizeJson_PreservesNfcAndNfdCodePointsWithoutNormalization()
    {
        var nfc = "{\"s\":\"\u00e9\"}"; // é (NFC)
        var nfd = "{\"s\":\"e\u0301\"}"; // e + combining acute (NFD)

        var cNfc = AuditHashChain.CanonicalizeJson(nfc);
        var cNfd = AuditHashChain.CanonicalizeJson(nfd);

        Assert.NotEqual(cNfc, cNfd);
    }

    [Fact]
    public void CanonicalizeJsonNumber_SupportsHighPrecisionUpTo1000DigitsAndRejectsOverflow()
    {
        var fortyDigits = "1234567890123456789012345678901234567890.12345000";
        Assert.Equal("1234567890123456789012345678901234567890.12345", AuditHashChain.CanonicalizeJsonNumber(fortyDigits));

        var thousandDigits = new string('9', 1000);
        Assert.Equal(thousandDigits, AuditHashChain.CanonicalizeJsonNumber(thousandDigits));

        var thousandAndOneDigits = new string('9', 1001);
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditHashChain.CanonicalizeJsonNumber(thousandAndOneDigits));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditHashChain.CanonicalizeJsonNumber("1e1001"));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditHashChain.CanonicalizeJsonNumber("1e-1001"));
    }

    [Fact]
    public void TruncateToMicrosecondsUtc_StripsSubMicrosecondTicksAndConvertsToUtc()
    {
        var localPlus3 = new DateTimeOffset(2026, 12, 1, 13, 20, 30, TimeSpan.FromHours(3)).AddTicks(1234567);
        var truncated = AuditHashChain.TruncateToMicrosecondsUtc(localPlus3);

        Assert.Equal(TimeSpan.Zero, truncated.Offset);
        Assert.Equal(0, truncated.Ticks % 10L);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 10, 20, 30, TimeSpan.Zero).AddTicks(1234560), truncated);
    }

    [Fact]
    public void ComputeRowHash_MatchesBrPlt33ExactEnvelope_GenesisAndChained()
    {
        var genesisInput = new AuditHashInput(
            Id: SampleId,
            TenantId: SampleTenantId,
            At: SampleAt,
            UserId: SampleUserId,
            EntityType: "user",
            EntityId: SampleUserId,
            Action: "login",
            Before: null,
            After: """{"family_id":"33333333-3333-3333-3333-333333333333"}""",
            Reason: null,
            IpAddress: "127.0.0.1",
            CorrelationId: null,
            ModuleCode: "platform",
            ProjectId: null,
            ActorType: "user",
            ChangedFields: ["b", "a"],
            UserAgent: "test-agent",
            ChainSeq: 1,
            PrevHash: null,
            HashVersion: 1);

        var canonicalBytes = AuditHashChain.BuildCanonicalEnvelopeUtf8(genesisInput);
        var canonicalText = Encoding.UTF8.GetString(canonicalBytes);

        // prev_hash must appear inside canonical JSON (null for Genesis), and changed_fields sorted
        Assert.Contains("\"prev_hash\":null", canonicalText);
        Assert.Contains("\"changed_fields\":[\"a\",\"b\"]", canonicalText);
        Assert.Contains("\"hash_version\":1", canonicalText);

        var manualGenesisInput = new byte[32 + canonicalBytes.Length];
        Buffer.BlockCopy(canonicalBytes, 0, manualGenesisInput, 32, canonicalBytes.Length);
        var expectedGenesisHash = SHA256.HashData(manualGenesisInput);

        var actualGenesisHash = AuditHashChain.ComputeRowHash(genesisInput);
        Assert.Equal(expectedGenesisHash, actualGenesisHash);

        // Chained row: prev_hash is BOTH the 32-byte prefix AND lowercase hex inside canonical JSON
        var row2Input = genesisInput with
        {
            Id = Guid.Parse("01960000-0000-7000-8000-000000000002"),
            ChainSeq = 2,
            PrevHash = actualGenesisHash
        };

        var row2Canonical = AuditHashChain.BuildCanonicalEnvelopeUtf8(row2Input);
        var row2CanonicalText = Encoding.UTF8.GetString(row2Canonical);
        var expectedHex = Convert.ToHexString(actualGenesisHash).ToLowerInvariant();
        Assert.Contains($"\"prev_hash\":\"{expectedHex}\"", row2CanonicalText);

        var manualRow2 = new byte[32 + row2Canonical.Length];
        Buffer.BlockCopy(actualGenesisHash, 0, manualRow2, 0, 32);
        Buffer.BlockCopy(row2Canonical, 0, manualRow2, 32, row2Canonical.Length);
        Assert.Equal(SHA256.HashData(manualRow2), AuditHashChain.ComputeRowHash(row2Input));
    }

    [Fact]
    public void AuditFieldMasker_MasksSensitiveKeysWithExactThreeStarsAndPreservesSafeFields()
    {
        var raw = """
            {
              "email": "user@acme.test",
              "password_hash": "argon2id$secret",
              "nested": {
                "token": "opaque-tok",
                "api_key": "k_live_123",
                "display_name": "مهندس"
              },
              "items": [
                { "jwt": "eyJhbGciOi...", "title": "Safe" }
              ]
            }
            """;

        var masked = AuditFieldMasker.MaskJson(raw);
        Assert.NotNull(masked);
        Assert.DoesNotContain("argon2id$secret", masked);
        Assert.DoesNotContain("opaque-tok", masked);
        Assert.DoesNotContain("k_live_123", masked);
        Assert.DoesNotContain("eyJhbGciOi", masked);
        Assert.Contains("\"password_hash\":\"***\"", masked);
        Assert.Contains("\"token\":\"***\"", masked);
        Assert.Contains("\"api_key\":\"***\"", masked);
        Assert.Contains("\"jwt\":\"***\"", masked);
        Assert.Contains("\"email\":\"user@acme.test\"", masked);
        Assert.Contains("\"display_name\":\"مهندس\"", masked);
        Assert.Contains("\"title\":\"Safe\"", masked);
    }

    [Fact]
    public void UnknownEmailFingerprint_IsKeyedHmacDeterministicAndKeySensitive()
    {
        const string email = "Admin.User@Acme.Test";
        const string keyA = "KeyMaterialAlphaAtLeast32BytesLongForHmacTest!";
        const string keyB = "KeyMaterialBravoAtLeast32BytesLongForHmacTest!";

        var fp1 = IdentityService.ComputeUnknownEmailFingerprint(email, keyA);
        var fp2 = IdentityService.ComputeUnknownEmailFingerprint("  admin.user@acme.test  ", keyA);
        var fpDifferentKey = IdentityService.ComputeUnknownEmailFingerprint(email, keyB);

        Assert.Equal(32, fp1.Length);
        Assert.Equal(fp1, fp2);
        Assert.NotEqual(fp1, fpDifferentKey);
        Assert.DoesNotContain("admin.user", fp1, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("empty", IdentityService.ComputeUnknownEmailFingerprint("   ", keyA));
        Assert.Equal("unconfigured", IdentityService.ComputeUnknownEmailFingerprint(email, string.Empty));
    }
}

