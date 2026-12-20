using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Construction.Platform.Core.Application.Files;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Files;

/// <summary>
/// Provider-neutral <see cref="IObjectStorage"/> adapter backed by UploadThing v7 REST API and
/// HMAC-SHA256 signed <c>ufs.sh</c> URLs. Uses <c>customId = storageKey</c> so every Platform file
/// row maps deterministically to its UploadThing object without exposing vendor IDs outside Platform.
/// </summary>
public sealed class UploadThingObjectStorage : IObjectStorage
{
    public const string HttpClientName = "uploadthing";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly UploadThingOptions _options;
    private readonly TimeProvider _clock;
    private readonly string _apiKey;
    private readonly string _appId;

    public UploadThingObjectStorage(
        IHttpClientFactory httpClientFactory,
        IOptions<UploadThingOptions> options,
        TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(options);

        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _clock = clock ?? TimeProvider.System;

        if (!_options.TryResolveCredentials(out _apiKey, out _appId))
        {
            throw new InvalidOperationException(
                "UploadThing object storage requires either Files:UploadThing:Token or both ApiKey and AppId.");
        }
    }

    public async Task<PresignedUpload> CreateUploadAsync(
        string storageKey,
        string contentType,
        long maxBytes,
        TimeSpan lifetime,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);

        var expiresInSeconds = Math.Max(60, (int)Math.Ceiling(lifetime.TotalSeconds));
        var fileName = Path.GetFileName(storageKey);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = storageKey;
        }

        var payload = new
        {
            fileName,
            fileSize = maxBytes,
            fileType = contentType,
            customId = storageKey,
            acl = _options.Acl,
            expiresIn = expiresInSeconds,
            contentDisposition = "attachment"
        };

        using var client = CreateClient();
        using var response = await client
            .PostAsJsonAsync("/v7/prepareUpload", payload, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var url = doc.RootElement.GetProperty("url").GetString()
            ?? throw new InvalidOperationException("UploadThing prepareUpload response did not include a URL.");

        var expiresAt = _clock.GetUtcNow() + TimeSpan.FromSeconds(expiresInSeconds);
        return new PresignedUpload(
            url,
            expiresAt,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Content-Type"] = contentType
            });
    }

    public async Task<StoredObjectInfo?> HeadAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);

        var fileKey = await ResolveFileKeyByCustomIdAsync(storageKey, cancellationToken).ConfigureAwait(false);
        if (fileKey is null)
        {
            return null;
        }

        var signedUrl = BuildSignedUrl(fileKey, TimeSpan.FromMinutes(2), null);
        using var client = _httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Head, signedUrl);
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var length = response.Content.Headers.ContentLength ?? 0L;
        var contentType = response.Content.Headers.ContentType?.MediaType;
        return new StoredObjectInfo(length, contentType, null);
    }

    public async Task<PresignedDownload> CreateDownloadAsync(
        string storageKey,
        TimeSpan lifetime,
        string safeDownloadName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);

        var fileKey = await ResolveFileKeyByCustomIdAsync(storageKey, cancellationToken).ConfigureAwait(false)
            ?? throw new FileNotFoundException("Object not found in UploadThing.", storageKey);

        var expiresAt = _clock.GetUtcNow() + lifetime;
        var url = BuildSignedUrl(fileKey, lifetime, safeDownloadName);
        return new PresignedDownload(url, expiresAt);
    }

    public async Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);

        using var client = CreateClient();
        using var response = await client
            .PostAsJsonAsync("/v6/deleteFiles", new { customIds = new[] { storageKey } }, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return;
        }

        response.EnsureSuccessStatusCode();
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var download = await CreateDownloadAsync(storageKey, TimeSpan.FromMinutes(5), Path.GetFileName(storageKey), cancellationToken)
            .ConfigureAwait(false);

        using var client = _httpClientFactory.CreateClient(HttpClientName);
        var response = await client
            .GetAsync(download.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            response.Dispose();
            throw new FileNotFoundException("Object not found in UploadThing.", storageKey);
        }

        response.EnsureSuccessStatusCode();
        var buffer = new MemoryStream();
        await using (var remote = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        {
            await remote.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        response.Dispose();
        buffer.Position = 0;
        return buffer;
    }

    public async Task WriteAsync(
        string storageKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        ArgumentNullException.ThrowIfNull(content);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var bytes = buffer.ToArray();

        var presigned = await CreateUploadAsync(
                storageKey,
                contentType,
                bytes.LongLength,
                TimeSpan.FromMinutes(10),
                cancellationToken)
            .ConfigureAwait(false);

        using var client = _httpClientFactory.CreateClient(HttpClientName);
        using var form = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        var fileName = Path.GetFileName(storageKey);
        form.Add(fileContent, "file", string.IsNullOrWhiteSpace(fileName) ? "file" : fileName);

        using var response = await client
            .PutAsync(presigned.Url, form, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Computes an UploadThing v7 HMAC-SHA256 signed <c>ufs.sh</c> URL locally with zero network round-trip.
    /// </summary>
    public string BuildSignedUrl(string fileKey, TimeSpan lifetime, string? safeDownloadName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileKey);

        var expiresMs = (_clock.GetUtcNow() + lifetime).ToUnixTimeMilliseconds();
        var baseUrl = $"https://{_appId}.{_options.CdnHostSuffix}/f/{Uri.EscapeDataString(fileKey)}?expires={expiresMs}";
        if (!string.IsNullOrWhiteSpace(safeDownloadName))
        {
            baseUrl += $"&disposition=attachment&filename={Uri.EscapeDataString(safeDownloadName)}";
        }

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_apiKey));
        var signatureBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(baseUrl));
        var signatureHex = Convert.ToHexString(signatureBytes).ToLowerInvariant();
        return $"{baseUrl}&signature=hmac-sha256={signatureHex}";
    }

    private HttpClient CreateClient()
    {
        var client = _httpClientFactory.CreateClient(HttpClientName);
        client.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/'));
        client.DefaultRequestHeaders.Remove("x-uploadthing-api-key");
        client.DefaultRequestHeaders.Add("x-uploadthing-api-key", _apiKey);
        return client;
    }

    private async Task<string?> ResolveFileKeyByCustomIdAsync(
        string storageKey,
        CancellationToken cancellationToken)
    {
        using var client = CreateClient();
        using var response = await client
            .PostAsJsonAsync("/v6/listFiles", new { limit = 50, offset = 0 }, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!doc.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var file in files.EnumerateArray())
        {
            var customId = file.TryGetProperty("customId", out var c) && c.ValueKind == JsonValueKind.String
                ? c.GetString()
                : null;
            if (string.Equals(customId, storageKey, StringComparison.Ordinal))
            {
                return file.TryGetProperty("key", out var k) ? k.GetString() : null;
            }
        }

        return null;
    }
}
