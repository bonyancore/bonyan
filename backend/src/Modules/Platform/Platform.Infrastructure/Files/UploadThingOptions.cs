using System.Text;
using System.Text.Json;

namespace Construction.Platform.Infrastructure.Files;

/// <summary>
/// Configuration for the UploadThing v7 object storage adapter (<see cref="UploadThingObjectStorage"/>).
/// Accepts either a base64-encoded <see cref="Token"/> (UploadThing v7 <c>UPLOADTHING_TOKEN</c>) or
/// explicit <see cref="ApiKey"/> and <see cref="AppId"/> values.
/// </summary>
public sealed class UploadThingOptions
{
    public const string SectionName = "Files:UploadThing";

    public string? Token { get; set; }
    public string? ApiKey { get; set; }
    public string? AppId { get; set; }
    public string BaseUrl { get; set; } = "https://api.uploadthing.com";
    public string CdnHostSuffix { get; set; } = "ufs.sh";
    public string Acl { get; set; } = "private";

    public bool IsConfigured => TryResolveCredentials(out _, out _);

    public bool TryResolveCredentials(out string apiKey, out string appId)
    {
        if (!string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(AppId))
        {
            apiKey = ApiKey.Trim();
            appId = AppId.Trim();
            return true;
        }

        if (!string.IsNullOrWhiteSpace(Token))
        {
            try
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(Token.Trim()));
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var key = root.TryGetProperty("apiKey", out var k) ? k.GetString() : null;
                var app = root.TryGetProperty("appId", out var a) ? a.GetString() : null;
                if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(app))
                {
                    apiKey = key.Trim();
                    appId = app.Trim();
                    return true;
                }
            }
            catch (FormatException) { }
            catch (JsonException) { }
        }

        apiKey = string.Empty;
        appId = string.Empty;
        return false;
    }
}
