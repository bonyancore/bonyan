using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Construction.Platform.Core.Application.Audit;

/// <summary>
/// Masks sensitive JSON fields as <c>"***"</c> before hashing and persistence per Spec 01 §6.4 BR-PLT-34.
/// Uses exact normalized key names (case-insensitive, snake/camel normalized) to avoid corrupting
/// unrelated business fields.
/// </summary>
public static class AuditFieldMasker
{
    public const string MaskValue = "***";

    private static readonly HashSet<string> SensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "password",
        "passwordhash",
        "mfasecretenc",
        "mfasecret",
        "recoveryhash",
        "recoveryhashes",
        "recoverycode",
        "recoverycodes",
        "token",
        "tokenhash",
        "refreshtoken",
        "accesstoken",
        "idtoken",
        "jwt",
        "secret",
        "clientsecret",
        "apikey",
        "privatekey",
        "authorization",
        "cookie",
        "bankaccount",
        "bankaccountnumber",
        "iban"
    };

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static bool IsSensitiveKey(string propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
        {
            return false;
        }

        var normalized = propertyName.Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        return SensitiveKeys.Contains(normalized);
    }

    public static string? MaskJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return json;
        }

        using var doc = JsonDocument.Parse(json);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            WriteMasked(writer, doc.RootElement);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteMasked(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in element.EnumerateObject())
                {
                    writer.WritePropertyName(prop.Name);
                    if (IsSensitiveKey(prop.Name) && prop.Value.ValueKind != JsonValueKind.Null)
                    {
                        writer.WriteStringValue(MaskValue);
                    }
                    else
                    {
                        WriteMasked(writer, prop.Value);
                    }
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteMasked(writer, item);
                }

                writer.WriteEndArray();
                break;

            default:
                element.WriteTo(writer);
                break;
        }
    }
}

