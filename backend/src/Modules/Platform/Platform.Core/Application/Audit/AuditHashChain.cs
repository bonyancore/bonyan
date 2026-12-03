using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Construction.Platform.Core.Application.Audit;

/// <summary>
/// Persisted row fields (everything except <c>row_hash</c>) hashed by <see cref="AuditHashChain"/>
/// per Spec 01 §6.4 BR-PLT-33:
/// <c>row_hash = SHA256(prev_hash || canonical_json(row without row_hash))</c>.
/// Note: <c>prev_hash</c> is included BOTH as the 32-byte prefix (32 zero bytes for Genesis)
/// AND inside the canonical JSON envelope as a lowercase 64-char hex string (or <c>null</c>).
/// </summary>
public sealed record AuditHashInput(
    Guid Id,
    Guid TenantId,
    DateTimeOffset At,
    Guid? UserId,
    string EntityType,
    Guid? EntityId,
    string Action,
    string? Before,
    string? After,
    string? Reason,
    string? IpAddress,
    Guid? CorrelationId,
    string ModuleCode,
    Guid? ProjectId,
    string ActorType,
    string[]? ChangedFields,
    string? UserAgent,
    long ChainSeq,
    byte[]? PrevHash,
    short HashVersion = AuditHashChain.CurrentVersion);

/// <summary>
/// Single source of truth for PLT-109 canonical JSON serialization and SHA-256 hash chaining.
/// Used identically by live writes, historical C# backfill, full-chain verification, and
/// bounded-range verification.
/// </summary>
public static class AuditHashChain
{
    public const short CurrentVersion = 1;
    public const int MaxNumericExponent = 1000;
    public const int MaxSignificantDigits = 1000;

    private static readonly byte[] GenesisPrevHashBytes = new byte[32];

    private static readonly JsonWriterOptions CanonicalWriterOptions = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Truncates a timestamp to UTC microsecond precision matching PostgreSQL <c>timestamptz</c>.</summary>
    public static DateTimeOffset TruncateToMicrosecondsUtc(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var ticks = utc.Ticks - (utc.Ticks % 10L); // 10 ticks = 1 microsecond
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    /// <summary>
    /// Computes the 32-byte SHA-256 <c>row_hash</c> per BR-PLT-33:
    /// <c>SHA256((prev_hash ?? 32 zero bytes) || UTF8(canonical_json(row without row_hash)))</c>.
    /// </summary>
    public static byte[] ComputeRowHash(AuditHashInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.HashVersion != CurrentVersion)
        {
            throw new NotSupportedException($"Unsupported audit hash_version '{input.HashVersion}'.");
        }

        if (input.PrevHash is not null && input.PrevHash.Length != 32)
        {
            throw new ArgumentException("prev_hash must be null or exactly 32 bytes.", nameof(input));
        }

        if (input.ChainSeq < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "chain_seq must be >= 1.");
        }

        var canonicalBytes = BuildCanonicalEnvelopeUtf8(input);
        var prevBytes = input.PrevHash ?? GenesisPrevHashBytes;

        var buffer = new byte[32 + canonicalBytes.Length];
        Buffer.BlockCopy(prevBytes, 0, buffer, 0, 32);
        Buffer.BlockCopy(canonicalBytes, 0, buffer, 32, canonicalBytes.Length);
        return SHA256.HashData(buffer);
    }

    /// <summary>Builds the exact UTF-8 canonical JSON envelope for a row (all persisted columns except <c>row_hash</c>).</summary>
    public static byte[] BuildCanonicalEnvelopeUtf8(AuditHashInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var truncatedAt = TruncateToMicrosecondsUtc(input.At);
        var prevHex = input.PrevHash is null ? null : Convert.ToHexString(input.PrevHash).ToLowerInvariant();
        var sortedChangedFields = input.ChangedFields is null
            ? null
            : input.ChangedFields.OrderBy(f => f, StringComparer.Ordinal).ToArray();

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, CanonicalWriterOptions))
        {
            writer.WriteStartObject();

            // Keys in strict StringComparer.Ordinal order (every persisted column except row_hash)
            writer.WriteString("action", input.Action);
            writer.WriteString("actor_type", input.ActorType);

            writer.WritePropertyName("after");
            WriteCanonicalJsonOrNull(writer, input.After);

            writer.WriteString("at", truncatedAt.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", System.Globalization.CultureInfo.InvariantCulture));

            writer.WritePropertyName("before");
            WriteCanonicalJsonOrNull(writer, input.Before);

            writer.WriteNumber("chain_seq", input.ChainSeq);

            writer.WritePropertyName("changed_fields");
            if (sortedChangedFields is null)
            {
                writer.WriteNullValue();
            }
            else
            {
                writer.WriteStartArray();
                foreach (var field in sortedChangedFields)
                {
                    writer.WriteStringValue(field);
                }

                writer.WriteEndArray();
            }

            WriteNullableGuid(writer, "correlation_id", input.CorrelationId);
            WriteNullableGuid(writer, "entity_id", input.EntityId);
            writer.WriteString("entity_type", input.EntityType);
            writer.WriteNumber("hash_version", input.HashVersion);
            writer.WriteString("id", input.Id.ToString("D"));
            WriteNullableString(writer, "ip_address", input.IpAddress);
            writer.WriteString("module_code", input.ModuleCode);
            WriteNullableString(writer, "prev_hash", prevHex);
            WriteNullableGuid(writer, "project_id", input.ProjectId);
            WriteNullableString(writer, "reason", input.Reason);
            writer.WriteString("tenant_id", input.TenantId.ToString("D"));
            WriteNullableString(writer, "user_agent", input.UserAgent);
            WriteNullableGuid(writer, "user_id", input.UserId);

            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Canonicalizes an arbitrary JSON payload so that <c>CanonicalizeJson(write_input) == CanonicalizeJson(jsonb_readback)</c>
    /// across PostgreSQL 17 <c>jsonb</c> round-trips for all numbers within the supported bounded domain.
    /// </summary>
    public static string CanonicalizeJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        using var doc = JsonDocument.Parse(json);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, CanonicalWriterOptions))
        {
            WriteCanonicalElement(writer, doc.RootElement);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Lossless pure-string base-10 numeric canonicalizer (zero <c>decimal</c>/<c>double</c> casts).
    /// Enforces <c>|exponent| &lt;= 1000</c> and <c>significantDigits &lt;= 1000</c>, expands scientific notation,
    /// strips insignificant leading/trailing zeros, and normalizes <c>-0</c> to <c>0</c>.
    /// </summary>
    public static string CanonicalizeJsonNumber(string rawNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawNumber);

        var span = rawNumber.AsSpan().Trim();
        var negative = false;
        var pos = 0;

        if (span[pos] == '-')
        {
            negative = true;
            pos++;
        }
        else if (span[pos] == '+')
        {
            pos++;
        }

        // Split mantissa and optional exponent
        var expIndex = -1;
        for (var i = pos; i < span.Length; i++)
        {
            if (span[i] is 'e' or 'E')
            {
                expIndex = i;
                break;
            }
        }

        var mantissa = expIndex >= 0 ? span[pos..expIndex] : span[pos..];
        var exponent = 0;

        if (expIndex >= 0)
        {
            var expSpan = span[(expIndex + 1)..];
            if (!int.TryParse(expSpan, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out exponent))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rawNumber),
                    $"JSON numeric exponent '{expSpan.ToString()}' exceeds supported domain (|exponent| <= {MaxNumericExponent}).");
            }

            if (exponent > MaxNumericExponent || exponent < -MaxNumericExponent)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rawNumber),
                    $"JSON numeric exponent {exponent} exceeds supported domain (|exponent| <= {MaxNumericExponent}).");
            }
        }

        var dotIndex = mantissa.IndexOf('.');
        var intPart = dotIndex >= 0 ? mantissa[..dotIndex] : mantissa;
        var fracPart = dotIndex >= 0 ? mantissa[(dotIndex + 1)..] : ReadOnlySpan<char>.Empty;

        // Combine all digits and track decimal point position from the left of digits
        var digitsBuilder = new StringBuilder(intPart.Length + fracPart.Length);
        digitsBuilder.Append(intPart);
        digitsBuilder.Append(fracPart);
        var digits = digitsBuilder.ToString();

        // Strip leading and trailing zeros from digits to find significant digits
        var firstNonZero = 0;
        while (firstNonZero < digits.Length && digits[firstNonZero] == '0')
        {
            firstNonZero++;
        }

        if (firstNonZero == digits.Length)
        {
            // Value is zero (-0, -0.0, 0e5 -> "0")
            return "0";
        }

        var lastNonZero = digits.Length - 1;
        while (lastNonZero > firstNonZero && digits[lastNonZero] == '0')
        {
            lastNonZero--;
        }

        var sigDigits = digits[firstNonZero..(lastNonZero + 1)];
        if (sigDigits.Length > MaxSignificantDigits)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rawNumber),
                $"JSON number has {sigDigits.Length} significant digits, exceeding supported domain (<= {MaxSignificantDigits}).");
        }

        // Position of decimal point relative to start of sigDigits:
        // Original decimal point was at intPart.Length; removing firstNonZero shifts it left by firstNonZero;
        // applying exponent shifts it right by exponent.
        var decimalPos = intPart.Length - firstNonZero + exponent;

        var result = new StringBuilder(sigDigits.Length + Math.Abs(decimalPos) + 4);
        if (negative)
        {
            result.Append('-');
        }

        if (decimalPos <= 0)
        {
            result.Append("0.");
            if (decimalPos < 0)
            {
                result.Append('0', -decimalPos);
            }

            result.Append(sigDigits);
        }
        else if (decimalPos >= sigDigits.Length)
        {
            result.Append(sigDigits);
            if (decimalPos > sigDigits.Length)
            {
                result.Append('0', decimalPos - sigDigits.Length);
            }
        }
        else
        {
            result.Append(sigDigits, 0, decimalPos);
            result.Append('.');
            result.Append(sigDigits, decimalPos, sigDigits.Length - decimalPos);
        }

        return result.ToString();
    }

    private static void WriteCanonicalJsonOrNull(Utf8JsonWriter writer, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            writer.WriteNullValue();
            return;
        }

        using var doc = JsonDocument.Parse(json);
        WriteCanonicalElement(writer, doc.RootElement);
    }

    private static void WriteCanonicalElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(prop.Name);
                    WriteCanonicalElement(writer, prop.Value);
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonicalElement(writer, item);
                }

                writer.WriteEndArray();
                break;

            case JsonValueKind.String:
                // Preserves exact UTF-8 code points (no NFC/NFD normalization), matching PostgreSQL jsonb.
                writer.WriteStringValue(element.GetString());
                break;

            case JsonValueKind.Number:
                writer.WriteRawValue(CanonicalizeJsonNumber(element.GetRawText()), skipInputValidation: true);
                break;

            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;

            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;

            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
            default:
                writer.WriteNullValue();
                break;
        }
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (value.HasValue)
        {
            writer.WriteString(name, value.Value.ToString("D"));
        }
        else
        {
            writer.WriteNull(name);
        }
    }
}

