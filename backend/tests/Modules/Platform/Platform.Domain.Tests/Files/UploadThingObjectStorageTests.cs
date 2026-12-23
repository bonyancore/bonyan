using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Construction.Platform.Infrastructure.Files;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Platform.Domain.Tests.Files;

public sealed class UploadThingObjectStorageTests
{
    private const string TestApiKey = "sk_live_test_secret_12345";
    private const string TestAppId = "app123xyz";
    private static readonly string[] DefaultRegions = ["sea1"];

    [Fact]
    public void Options_Decodes_Base64_Token()
    {
        var json = JsonSerializer.Serialize(new { apiKey = TestApiKey, appId = TestAppId, regions = DefaultRegions });
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

        var options = new UploadThingOptions { Token = token };

        Assert.True(options.IsConfigured);
        Assert.True(options.TryResolveCredentials(out var key, out var app));
        Assert.Equal(TestApiKey, key);
        Assert.Equal(TestAppId, app);
    }

    [Fact]
    public void BuildSignedUrl_Produces_Valid_HmacSha256_Signature()
    {
        var fixedNow = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(fixedNow);
        var storage = new UploadThingObjectStorage(
            new StubHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            Options.Create(new UploadThingOptions { ApiKey = TestApiKey, AppId = TestAppId }),
            clock);

        var url = storage.BuildSignedUrl("file-key-abc", TimeSpan.FromMinutes(10), "report.pdf");
        var marker = "&signature=hmac-sha256=";
        var idx = url.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(idx > 0);

        var unsignedPart = url[..idx];
        var sig = url[(idx + marker.Length)..];
        var expectedExpires = (fixedNow + TimeSpan.FromMinutes(10)).ToUnixTimeMilliseconds();
        Assert.Contains($"https://{TestAppId}.ufs.sh/f/file-key-abc?expires={expectedExpires}", unsignedPart);
        Assert.Contains("filename=report.pdf", unsignedPart);

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(TestApiKey));
        var expectedSig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(unsignedPart))).ToLowerInvariant();
        Assert.Equal(expectedSig, sig);
    }

    [Fact]
    public async Task CreateUpload_Posts_To_V7_PrepareUpload_With_ApiKey()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;
        var factory = new StubHttpClientFactory(req =>
        {
            captured = req;
            capturedBody = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"key":"k1","url":"https://upload.example/put"}""", Encoding.UTF8, "application/json")
            };
        });

        var storage = new UploadThingObjectStorage(
            factory,
            Options.Create(new UploadThingOptions { ApiKey = TestApiKey, AppId = TestAppId }));

        var upload = await storage.CreateUploadAsync("tenant/proj/doc.pdf", "application/pdf", 2048, TimeSpan.FromMinutes(5));

        Assert.Equal("https://upload.example/put", upload.Url);
        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Post, captured!.Method);
        Assert.Equal("/v7/prepareUpload", captured.RequestUri!.AbsolutePath);
        Assert.Equal(TestApiKey, captured.Headers.GetValues("x-uploadthing-api-key").Single());
        Assert.Contains("\"customId\":\"tenant/proj/doc.pdf\"", capturedBody);
        Assert.Contains("\"acl\":\"private\"", capturedBody);
    }

    [Fact]
    public async Task Head_And_Delete_Use_CustomId_Lookup()
    {
        var requests = new List<string>();
        var factory = new StubHttpClientFactory(req =>
        {
            requests.Add($"{req.Method} {req.RequestUri!.Host}{req.RequestUri.AbsolutePath}");
            if (req.RequestUri.AbsolutePath == "/v6/listFiles")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"files":[{"key":"ut-key-1","customId":"t/file.pdf"}]}""", Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Head)
            {
                var resp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(Array.Empty<byte>())
                };
                resp.Content.Headers.ContentLength = 4210;
                resp.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
                return resp;
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var storage = new UploadThingObjectStorage(
            factory,
            Options.Create(new UploadThingOptions { ApiKey = TestApiKey, AppId = TestAppId }));

        var info = await storage.HeadAsync("t/file.pdf");
        Assert.NotNull(info);
        Assert.Equal(4210, info!.SizeBytes);
        Assert.Equal("application/pdf", info.ContentType);

        await storage.DeleteAsync("t/file.pdf");
        Assert.Contains(requests, r => r.EndsWith("/v6/deleteFiles", StringComparison.Ordinal));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class StubHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler(handler));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }
}
