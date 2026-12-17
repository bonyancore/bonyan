using System.Net;
using System.Net.Http.Json;
using Construction.GoldenProject.Tests.Seed;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Construction.GoldenProject.Tests.Support;

/// <summary>
/// Authenticated HTTP helpers for GoldenProject scenarios: adds <c>Idempotency-Key</c>,
/// <c>If-Match</c> ETag formatting, and per-role clients.
/// </summary>
public sealed class GoldenApiClient(WebApplicationFactory<Program> factory, GoldenTenant tenant)
{
    private readonly GoldenTenantSeeder _seeder = new(factory);

    public HttpClient ForRole(string role) => _seeder.ClientFor(tenant.TenantId, tenant.Users[role]);

    public static string Tag(uint rowVersion) => ETagHelper.ToETag(rowVersion);

    public static string Tag(int rowVersion) => ETagHelper.ToETag(unchecked((uint)rowVersion));

    public static async Task<HttpResponseMessage> RequestAsync(
        HttpClient client, HttpMethod method, string url, object? body = null, string? ifMatch = null)
    {
        using var message = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            message.Content = JsonContent.Create(body, body.GetType());
        }

        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        if (ifMatch is not null)
        {
            message.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(message).ConfigureAwait(false);
    }

    public static async Task<HttpStatusCode> StatusAsync(
        HttpClient client, HttpMethod method, string url, object? body = null, string? ifMatch = null)
    {
        using var response = await RequestAsync(client, method, url, body, ifMatch).ConfigureAwait(false);
        return response.StatusCode;
    }

    public static async Task<T> SendAsync<T>(
        HttpClient client, HttpMethod method, string url, object? body = null, string? ifMatch = null)
    {
        using var response = await RequestAsync(client, method, url, body, ifMatch).ConfigureAwait(false);
        Assert.True(
            response.IsSuccessStatusCode,
            $"{method} {url} -> {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync().ConfigureAwait(false)}");
        return (await response.Content.ReadFromJsonAsync<T>().ConfigureAwait(false))!;
    }

    public static async Task SendNoContentAsync(
        HttpClient client, HttpMethod method, string url, object? body = null, string? ifMatch = null)
    {
        using var response = await RequestAsync(client, method, url, body, ifMatch).ConfigureAwait(false);
        Assert.True(
            response.IsSuccessStatusCode,
            $"{method} {url} -> {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync().ConfigureAwait(false)}");
    }
}
